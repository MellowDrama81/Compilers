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

    private static double IntegerOrInfinity(IValue value)
    {
        double number = Math.Truncate(Operations.ToArithmetic(value).AsDouble());
        return double.IsNaN(number) ? 0 : number;
    }

    private static long Position(IValue value, long length)
    {
        double index = IntegerOrInfinity(value);
        return index < 0 ? (long)Math.Max(0, length + index) : (long)Math.Min(index, length);
    }

    private static IValue At(IValue array, IReadOnlyList<IValue> args)
    {
        long length = ReadLength(array);
        double index = IntegerOrInfinity(Arguments.Get(args, 0));
        if (index < 0) index += length;
        return index >= 0 && index < length ? Read(array, ElementKey((long)index)) : UndefinedValue.Instance;
    }

    private static long Search(IValue array, IReadOnlyList<IValue> args, bool backwards, bool includes)
    {
        long length = ReadLength(array);
        if (length == 0) return -1;
        double bound = args.Count < 2 && backwards ? length - 1 : IntegerOrInfinity(Arguments.Get(args, 1));
        if (bound < 0) bound += length;
        if (backwards ? bound < 0 : bound >= length) return -1;
        long start = (long)Math.Clamp(bound, 0, length - 1);
        long step = backwards ? -1 : 1;
        IValue sought = Arguments.Get(args, 0);
        for (long index = start; index >= 0 && index < length; index += step)
        {
            StringValue key = ElementKey(index);
            if (includes)
            {
                if (Operations.SameValueZero(Read(array, key), sought)) return index;
            }
            else if (Operations.In(key, array) && Operations.StrictlyEquals(Read(array, key), sought)) return index;
        }
        return -1;
    }

    private static IValue Join(IValue array, IReadOnlyList<IValue> args)
    {
        long length = ReadLength(array);
        string separator = Arguments.Text(args, 0, ",");
        joining ??= new HashSet<IValue>(ReferenceEqualityComparer.Instance);
        if (!joining.Add(array)) return new StringValue("");
        try
        {
            System.Text.StringBuilder result = new();
            for (long index = 0; index < length; index++)
            {
                if (index > 0) result.Append(separator);
                result.Append(JoinText(Read(array, ElementKey(index))));
            }
            return new StringValue(result.ToString());
        }
        finally { joining.Remove(array); }
    }

    private static IValue VisitArray(IValue array, IReadOnlyList<IValue> args, string method)
    {
        long length = ReadLength(array);
        IFunction callback = Arguments.Function(args, 0, method);
        IValue thisArg = Arguments.Get(args, 1);
        bool backwards = method is "findLast" or "findLastIndex";
        bool visitHoles = backwards || method is "find" or "findIndex";
        for (long count = 0; count < length; count++)
        {
            long index = backwards ? length - 1 - count : count;
            StringValue key = ElementKey(index);
            if (!visitHoles && !Operations.In(key, array)) continue;
            IValue item = Read(array, key);
            bool match = callback.Call(thisArg, [item, new IntegerValue(index), array]).AsBool();
            if (visitHoles && match) return method is "findIndex" or "findLastIndex" ? new IntegerValue(index) : item;
            if (method == "every" && !match) return BooleanValue.False;
            if (method == "some" && match) return BooleanValue.True;
        }
        return method switch
        {
            "every" => BooleanValue.True,
            "some" => BooleanValue.False,
            "findIndex" or "findLastIndex" => new IntegerValue(-1),
            _ => UndefinedValue.Instance,
        };
    }

    private static IValue Transform(IValue array, IReadOnlyList<IValue> args, bool filter)
    {
        long length = ReadLength(array);
        IFunction callback = Arguments.Function(args, 0, filter ? "filter" : "map");
        IValue result = ArraySpeciesCreate(array, filter ? 0 : length);
        IValue thisArg = Arguments.Get(args, 1);
        long next = 0;
        for (long index = 0; index < length; index++)
        {
            StringValue key = ElementKey(index);
            if (!Operations.In(key, array)) continue;
            IValue value = Read(array, key);
            IValue mapped = callback.Call(thisArg, [value, new IntegerValue(index), array]);
            if (!filter) DefineElement(result, index, mapped);
            else if (mapped.AsBool()) DefineElement(result, next++, value);
        }
        return result;
    }

    private static IValue Concat(IValue array, IReadOnlyList<IValue> args)
    {
        IValue result = ArraySpeciesCreate(array, 0);
        long next = 0;
        foreach (IValue value in args.Prepend(array))
        {
            bool spread = false;
            if (PropertyAccess.IsObject(value))
            {
                IValue setting = Read(value, SymbolValue.IsConcatSpreadable);
                spread = setting is UndefinedValue ? Globals.IsArray(value) : setting.AsBool();
            }
            if (!spread)
            {
                CheckLength(next + 1);
                DefineElement(result, next++, value);
                continue;
            }
            long length = ReadLength(value);
            CheckLength(next + length);
            for (long index = 0; index < length; index++, next++)
            {
                StringValue key = ElementKey(index);
                if (Operations.In(key, value)) DefineElement(result, next, Read(value, key));
            }
        }
        WriteLength(result, next);
        return result;
    }

    private static IValue FlattenArray(IValue array, IReadOnlyList<IValue> args, bool map)
    {
        long length = ReadLength(array);
        double depth = map || Arguments.IsMissing(args, 0) ? 1 : Math.Max(0, IntegerOrInfinity(args[0]));
        IFunction? mapper = map ? Arguments.Function(args, 0, "flatMap") : null;
        IValue result = ArraySpeciesCreate(array, 0);
        IValue thisArg = Arguments.Get(args, 1);
        Stack<FlattenFrame> stack = new();
        FlattenFrame frame = new(array, length, depth, 0);
        long next = 0;
        while (true)
        {
            if (frame.Index >= frame.Length)
            {
                if (!stack.TryPop(out frame)) return result;
                continue;
            }
            long index = frame.Index;
            frame = frame with { Index = index + 1 };
            StringValue key = ElementKey(index);
            if (!Operations.In(key, frame.Source)) continue;
            IValue value = Read(frame.Source, key);
            if (mapper is not null && stack.Count == 0) value = mapper.Call(thisArg, [value, new IntegerValue(index), array]);
            if (frame.Depth > 0 && Globals.IsArray(value))
            {
                if (stack.Count >= 1024)
                    throw new ScriptException(new ErrorValue("RangeError", "Array flattening exceeds the nesting limit"));
                stack.Push(frame);
                frame = new FlattenFrame(value, ReadLength(value), frame.Depth - 1, 0);
            }
            else
            {
                CheckLength(next + 1);
                DefineElement(result, next++, value);
            }
        }
    }

    private readonly record struct FlattenFrame(IValue Source, long Length, double Depth, long Index);

    private static IValue Reduce(IValue array, IReadOnlyList<IValue> args, bool backwards)
    {
        long length = ReadLength(array);
        IFunction callback = Arguments.Function(args, 0, backwards ? "reduceRight" : "reduce");
        IValue? accumulator = args.Count > 1 ? args[1] : null;
        for (long count = 0; count < length; count++)
        {
            long index = backwards ? length - 1 - count : count;
            StringValue key = ElementKey(index);
            if (!Operations.In(key, array)) continue;
            IValue value = Read(array, key);
            accumulator = accumulator is null ? value : callback.Call(UndefinedValue.Instance,
                [accumulator, value, new IntegerValue(index), array]);
        }
        return accumulator ?? throw new ScriptException(new ErrorValue("TypeError", "Reduce of empty array with no initial value"));
    }

    private static void DefineElement(IValue array, long index, IValue value)
    {
        if (!ObjectOperations.Define(array, ElementKey(index), new PropertyDescriptor(true, true, value, true)))
            throw new ScriptException(new ErrorValue("TypeError", "Cannot define the array element"));
    }

    private static IValue Fill(IValue array, IReadOnlyList<IValue> args)
    {
        long length = ReadLength(array);
        long start = Position(Arguments.Get(args, 1), length);
        long end = Arguments.IsMissing(args, 2) ? length : Position(args[2], length);
        IValue value = Arguments.Get(args, 0);
        for (long index = start; index < end; index++) Write(array, ElementKey(index), value);
        return array;
    }

    private static IValue CopyWithin(IValue array, IReadOnlyList<IValue> args)
    {
        long length = ReadLength(array);
        long target = Position(Arguments.Get(args, 0), length);
        long start = Position(Arguments.Get(args, 1), length);
        long end = Arguments.IsMissing(args, 2) ? length : Position(args[2], length);
        long count = Math.Max(0, Math.Min(end - start, length - target));
        if (start < target && target < start + count)
        {
            for (long index = count - 1; index >= 0; index--) MoveElement(array, start + index, target + index);
        }
        else
        {
            for (long index = 0; index < count; index++) MoveElement(array, start + index, target + index);
        }
        return array;
    }

    private static ListValue CreateArray(long length)
    {
        if (length > uint.MaxValue) throw new ScriptException(new ErrorValue("RangeError", "Invalid array length"));
        return ListValue.CreateSparse((uint)length);
    }

    private static IValue CopyArray(IValue array, IReadOnlyList<IValue> args, string method)
    {
        IValue comparator = Arguments.Get(args, 0);
        if (method == "toSorted" && comparator is not (UndefinedValue or IFunction))
            throw new ScriptException(new ErrorValue("TypeError", "The array sort comparator must be a function"));
        long length = ReadLength(array);
        if (method == "toSpliced")
        {
            long start = Position(Arguments.Get(args, 0), length);
            long skip = args.Count switch
            {
                0 => 0,
                1 => length - start,
                _ => (long)Math.Clamp(IntegerOrInfinity(args[1]), 0, length - start),
            };
            int inserted = Math.Max(0, args.Count - 2);
            long resultLength = length - skip + inserted;
            CheckLength(resultLength);
            ListValue result = CreateArray(resultLength);
            for (long index = 0; index < start; index++) DefineElement(result, index, Read(array, ElementKey(index)));
            for (int index = 0; index < inserted; index++) DefineElement(result, start + index, args[2 + index]);
            for (long index = start + inserted; index < resultLength; index++)
                DefineElement(result, index, Read(array, ElementKey(index + skip - inserted)));
            return result;
        }
        double replacement = -1;
        if (method == "with")
        {
            replacement = IntegerOrInfinity(Arguments.Get(args, 0));
            if (replacement < 0) replacement += length;
            if (replacement < 0 || replacement >= length)
                throw new ScriptException(new ErrorValue("RangeError", "Invalid array index"));
        }
        ListValue copy = CreateArray(length);
        bool reverse = method == "toReversed";
        for (long index = 0; index < length; index++)
        {
            long from = reverse ? length - 1 - index : index;
            DefineElement(copy, index, index == replacement ? Arguments.Get(args, 1) : Read(array, ElementKey(from)));
        }
        return method == "toSorted" ? Sort(copy, comparator) : copy;
    }

    internal static StringValue LocaleString(IValue array, long length, IReadOnlyList<IValue> args)
    {
        IValue[] arguments = [Arguments.Get(args, 0), Arguments.Get(args, 1)];
        StringValue method = new("toLocaleString");
        System.Text.StringBuilder result = new();
        for (long index = 0; index < length; index++)
        {
            if (index != 0) result.Append(',');
            IValue value = Read(array, ElementKey(index));
            if (Operations.IsNullish(value)) continue;
            if (PropertyAccess.Get(value, method, value) is not IFunction format)
                throw new ScriptException(new ErrorValue("TypeError", "The element's toLocaleString method is not callable"));
            result.Append(format.Call(value, arguments).AsString());
        }
        return new StringValue(result.ToString());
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
            return CreateArray(length);
        IFunction factory = CallOperations.RequireConstructor(constructor);
        return CallOperations.Construct(factory, [new IntegerValue(length)], factory);
    }
}
