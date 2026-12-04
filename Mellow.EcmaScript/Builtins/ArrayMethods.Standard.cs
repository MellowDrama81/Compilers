using System.Globalization;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

public static partial class ArrayMethods
{
    private static NativeFunction ArrayMethod(string name, int arity, Func<ListValue, IReadOnlyList<IValue>, IValue> legacy,
        Func<IValue, IReadOnlyList<IValue>, IValue> standard) =>
        new(name, (receiver, args) => Realm.Current.IsStandards
            ? standard(Conversions.ToObject(receiver), args)
            : legacy(receiver as ListValue ?? throw new Exception($"{name} called on something that isn't a list"), args))
        { Arity = arity };

    private static readonly StringValue lengthProperty = new("length");
    private static StringValue ElementKey(long index) => new(index.ToString(CultureInfo.InvariantCulture));
    private static IValue Read(IValue target, IValue key) => PropertyAccess.Get(target, key, target);

    private static void Write(IValue target, IValue key, IValue value)
    {
        if (!ObjectOperations.Set(target, key, value, target))
            throw new ScriptException(new ErrorValue("TypeError", $"Cannot set array property '{key}'"));
    }

    private static long ReadLength(IValue target)
    {
        double value = Read(target, lengthProperty).AsDouble();
        return double.IsNaN(value) || value <= 0 ? 0 : (long)Math.Min(Math.Truncate(value), Operations.MaxExactInteger - 1);
    }

    private static void WriteLength(IValue target, long length) => Write(target, lengthProperty, new IntegerValue(length));

    private static void CheckLength(long length)
    {
        if (length >= Operations.MaxExactInteger)
            throw new ScriptException(new ErrorValue("TypeError", "The array-like length exceeds the maximum safe integer"));
    }

    private static long Position(IValue value, long length)
    {
        double index = Math.Truncate(value.AsDouble());
        if (double.IsNaN(index)) return 0;
        return index < 0 ? (long)Math.Max(0, length + index) : (long)Math.Min(index, length);
    }

    private static IValue Push(IValue list, IReadOnlyList<IValue> values)
    {
        long length = ReadLength(list);
        CheckLength(length + values.Count);
        foreach (IValue value in values) Write(list, ElementKey(length++), value);
        WriteLength(list, length);
        return new IntegerValue(length);
    }

    private static IValue Pop(IValue list)
    {
        long length = ReadLength(list);
        if (length == 0)
        {
            WriteLength(list, 0);
            return UndefinedValue.Instance;
        }
        IValue key = ElementKey(length - 1);
        IValue value = Read(list, key);
        DeleteElement(list, key);
        WriteLength(list, length - 1);
        return value;
    }

    private static IValue Shift(IValue list)
    {
        long length = ReadLength(list);
        if (length == 0)
        {
            WriteLength(list, 0);
            return UndefinedValue.Instance;
        }
        IValue value = Read(list, ElementKey(0));
        for (long index = 1; index < length; index++) MoveElement(list, index, index - 1);
        DeleteElement(list, ElementKey(length - 1));
        WriteLength(list, length - 1);
        return value;
    }

    private static IValue Unshift(IValue list, IReadOnlyList<IValue> values)
    {
        long length = ReadLength(list);
        CheckLength(length + values.Count);
        if (values.Count != 0)
        {
            for (long index = length - 1; index >= 0; index--) MoveElement(list, index, index + values.Count);
            for (int index = 0; index < values.Count; index++) Write(list, ElementKey(index), values[index]);
        }
        IntegerValue result = new(length + values.Count);
        WriteLength(list, result.Value);
        return result;
    }

    private static IValue Splice(IValue list, IReadOnlyList<IValue> args)
    {
        long length = ReadLength(list);
        long start = Position(Arguments.Get(args, 0), length);
        long removedCount = args.Count switch
        {
            0 => 0,
            1 => length - start,
            _ => DeleteCount(args[1], length - start),
        };
        long inserted = Math.Max(0, args.Count - 2);
        long newLength = length - removedCount + inserted;
        CheckLength(newLength);
        IValue removed = ArraySpeciesCreate(list, removedCount);
        for (long index = 0; index < removedCount; index++)
        {
            StringValue key = ElementKey(start + index);
            if (Operations.In(key, list) &&
                !ObjectOperations.Define(removed, ElementKey(index), new PropertyDescriptor(true, true, Read(list, key), true)))
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot define deleted element '{index}'"));
        }
        WriteLength(removed, removedCount);

        if (inserted < removedCount)
        {
            for (long index = start; index < length - removedCount; index++)
                MoveElement(list, index + removedCount, index + inserted);
            for (long index = length - 1; index >= newLength; index--) DeleteElement(list, ElementKey(index));
        }
        else if (inserted > removedCount)
        {
            for (long index = length - removedCount - 1; index >= start; index--)
                MoveElement(list, index + removedCount, index + inserted);
        }
        for (int index = 0; index < inserted; index++) Write(list, ElementKey(start + index), args[index + 2]);
        WriteLength(list, newLength);
        return removed;
    }

    private static IValue Slice(IValue source, IReadOnlyList<IValue> arguments)
    {
        long length = ReadLength(source);
        long start = Position(Arguments.Get(arguments, 0), length);
        IValue endArgument = Arguments.Get(arguments, 1);
        long end = endArgument is UndefinedValue ? length : Position(endArgument, length);
        long count = Math.Max(end - start, 0);
        IValue result = ArraySpeciesCreate(source, count);
        for (long index = 0; index < count; index++)
        {
            IValue key = ElementKey(start + index);
            if (Operations.In(key, source) &&
                !ObjectOperations.Define(result, ElementKey(index), new PropertyDescriptor(true, true, Read(source, key), true)))
                throw new ScriptException(new ErrorValue("TypeError", "Cannot create a property on the sliced array"));
        }
        WriteLength(result, count);
        return result;
    }

    private static long DeleteCount(IValue value, long remaining)
    {
        double count = Math.Truncate(value.AsDouble());
        return double.IsNaN(count) ? 0 : (long)Math.Clamp(count, 0, remaining);
    }

    private static IValue Reverse(IValue list)
    {
        long length = ReadLength(list);
        for (long index = 0; index < length / 2; index++)
        {
            StringValue lower = ElementKey(index);
            StringValue upper = ElementKey(length - 1 - index);
            bool lowerExists = Operations.In(lower, list);
            IValue? lowerValue = lowerExists ? Read(list, lower) : null;
            bool upperExists = Operations.In(upper, list);
            IValue? upperValue = upperExists ? Read(list, upper) : null;
            if (lowerExists && upperExists)
            {
                Write(list, lower, upperValue!);
                Write(list, upper, lowerValue!);
            }
            else if (upperExists)
            {
                Write(list, lower, upperValue!);
                DeleteElement(list, upper);
            }
            else if (lowerExists)
            {
                DeleteElement(list, lower);
                Write(list, upper, lowerValue!);
            }
        }
        return list;
    }

    private static IValue Sort(IValue list, IValue comparator)
    {
        Comparison<IValue> compare = comparator switch
        {
            UndefinedValue => (left, right) => string.CompareOrdinal(left.AsString(), right.AsString()),
            IFunction function => CompareWith(function),
            _ => throw new ScriptException(new ErrorValue("TypeError", "The array sort comparator must be a function")),
        };
        long length = ReadLength(list);
        List<IValue> items = [];
        for (long index = 0; index < length; index++)
        {
            StringValue key = ElementKey(index);
            if (Operations.In(key, list)) items.Add(Read(list, key));
        }
        IValue[] sorted;
        try
        {
            sorted = items.Where(item => item is not UndefinedValue).OrderBy(item => item, Comparer<IValue>.Create(compare))
                .Concat(items.Where(item => item is UndefinedValue)).ToArray();
        }
        catch (InvalidOperationException exception) when (exception.InnerException is ScriptException abrupt)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(abrupt);
            throw;
        }
        long position = 0;
        foreach (IValue item in sorted) Write(list, ElementKey(position++), item);
        while (position < length) DeleteElement(list, ElementKey(position++));
        return list;
    }

    private static void MoveElement(IValue list, long from, long to)
    {
        StringValue source = ElementKey(from);
        StringValue target = ElementKey(to);
        if (Operations.In(source, list)) Write(list, target, Read(list, source));
        else DeleteElement(list, target);
    }

    private static void DeleteElement(IValue list, IValue key)
    {
        if (!ObjectOperations.Delete(list, key))
            throw new ScriptException(new ErrorValue("TypeError", $"Cannot delete array property '{key}'"));
    }

    private static IValue ArraySpeciesCreate(IValue original, long length)
    {
        IValue constructor = UndefinedValue.Instance;
        if (Globals.IsArray(original))
        {
            constructor = Read(original, new StringValue("constructor"));
            if (constructor is IFunction function && CallOperations.IsConstructor(function))
            {
                Realm owner = CallOperations.RealmOf(function);
                if (!ReferenceEquals(owner, Realm.Current) && ReferenceEquals(function, owner.IntrinsicArrayConstructor))
                    constructor = UndefinedValue.Instance;
            }
            if (PropertyAccess.IsObject(constructor))
            {
                constructor = Read(constructor, SymbolValue.Species);
                if (constructor is NullValue) constructor = UndefinedValue.Instance;
            }
        }
        if (constructor is UndefinedValue)
        {
            if (length > uint.MaxValue) throw new ScriptException(new ErrorValue("RangeError", "Invalid array length"));
            return ListValue.CreateSparse((uint)length);
        }
        IFunction factory = CallOperations.RequireConstructor(constructor);
        return CallOperations.Construct(factory, [new IntegerValue(length)], factory);
    }
}
