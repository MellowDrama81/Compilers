using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Values;
using Mellow.EcmaScript.Syntax;
using System.Numerics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators
{
    public static class Operations
    {
        /// <summary>
        /// The longest string the runtime creates, which is the longest string .NET can allocate. Longer results throw a
        /// RangeError, as engines do, instead of an OutOfMemoryException that would escape to the host.
        /// </summary>
        internal const int MaxStringLength = 0x3FFFFFDF;

        /// <summary>Throws a RangeError if a string of <paramref name="length"/> code units would exceed <see cref="MaxStringLength"/>.</summary>
        internal static void RequireStringLength(long length)
        {
            if (length > MaxStringLength) throw new ScriptException(new ErrorValue("RangeError", "Invalid string length"));
        }

        /// <summary>Concatenates two strings, throwing a RangeError if the result would be too long.</summary>
        internal static string Concat(string left, string right)
        {
            RequireStringLength((long)left.Length + right.Length);
            return string.Concat(left, right);
        }

        /// <summary>Appends <paramref name="text"/>, throwing a RangeError if the result would be too long.</summary>
        internal static System.Text.StringBuilder AppendChecked(System.Text.StringBuilder builder, string text)
        {
            RequireStringLength((long)builder.Length + text.Length);
            return builder.Append(text);
        }

        /// <summary>Joins strings with a separator, throwing a RangeError if the result would be too long.</summary>
        internal static string Join(string separator, IEnumerable<string> parts)
        {
            System.Text.StringBuilder result = new();
            bool first = true;
            foreach (string part in parts)
            {
                if (!first) AppendChecked(result, separator);
                AppendChecked(result, part);
                first = false;
            }
            return result.ToString();
        }

        public static IValue Negative(IValue value)
        {
            value = ToNumeric(value);
            if (value is BigIntValue big) return new BigIntValue(-big.Value);
            // -0 is a number of its own, as in JavaScript: 1 / -0 is -Infinity.
            return value is IntegerValue integer && integer.Value != 0
                ? new IntegerValue(-integer.Value)
                : new NumberValue(-value.AsDouble());
        }

        public static IValue Positive(IValue value) => ToArithmetic(value);

        public static IValue BitwiseNot(IValue value)
        {
            value = ToNumeric(value);
            return value is BigIntValue big ? new BigIntValue(-big.Value - 1) : new IntegerValue(~ToInt32(value));
        }

        public static IValue LogicalNot(IValue value)
        {
            return BooleanValue.From(!value.AsBool());
        }

        public static IValue Add(IValue left, IValue right)
        {
            // As in JavaScript, objects become primitives first: [1, 2] + "" is "1,2", a date is its text, and an object
            // with a valueOf method can be added as a number.
            left = Conversions.ToPrimitive(left, PrimitiveHint.Default);
            right = Conversions.ToPrimitive(right, PrimitiveHint.Default);

            if (left is StringValue || right is StringValue || left is CharacterValue || right is CharacterValue)
                return new StringValue(Concat(left.AsString(), right.AsString()));

            return BigIntOperations.Binary(left, right, (a, b) => a + b)
                ?? Arithmetic(left, right, (a, b) => checked(a + b), (a, b) => a + b);
        }

        public static IValue Subtract(IValue left, IValue right)
        {
            (left, right) = NumericOperands(left, right);
            return BigIntOperations.Binary(left, right, (a, b) => a - b)
                ?? Arithmetic(left, right, (a, b) => checked(a - b), (a, b) => a - b);
        }

        public static IValue Multiply(IValue left, IValue right)
        {
            (left, right) = NumericOperands(left, right);
            if (BigIntOperations.Binary(left, right, (a, b) => a * b) is IValue big) return big;
            // 0 times a negative number is -0, which only a number can hold.
            if (left is IntegerValue { Value: 0 } && right is IntegerValue { Value: < 0 }
                || right is IntegerValue { Value: 0 } && left is IntegerValue { Value: < 0 })
                return new NumberValue(-0.0);
            return Arithmetic(left, right, (a, b) => checked(a * b), (a, b) => a * b);
        }

        /// <summary>
        /// Dividing integers gives an integer when the result is exact (<c>6 / 2</c> is 3) and a number otherwise
        /// (<c>7 / 2</c> is 3.5), so results match JavaScript's. Dividing by zero gives Infinity, -Infinity or NaN, as in
        /// JavaScript, rather than an error.
        /// </summary>
        public static IValue Divide(IValue left, IValue right)
        {
            (left, right) = NumericOperands(left, right);
            // BigInt division truncates, as in JavaScript.
            if (BigIntOperations.Binary(left, right, BigIntOperations.Divide) is IValue big) return big;

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                long dividend = integerLeft.Value, divisor = integerRight.Value;
                if (divisor == 0) return new NumberValue(dividend / 0.0);
                // 0 divided by a negative number is -0.
                if (dividend == 0 && divisor < 0) return new NumberValue(-0.0);
                return dividend % divisor == 0 ? new IntegerValue(dividend / divisor) : new NumberValue((double)dividend / divisor);
            }

            return new NumberValue(left.AsDouble() / right.AsDouble());
        }

        /// <summary>The remainder, with the sign of the left side, as in JavaScript. A remainder after dividing by zero is NaN.</summary>
        public static IValue Modulo(IValue left, IValue right)
        {
            (left, right) = NumericOperands(left, right);
            if (BigIntOperations.Binary(left, right, BigIntOperations.Remainder) is IValue big) return big;

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                if (integerRight.Value == 0) return new NumberValue(double.NaN);
                long remainder = integerLeft.Value % integerRight.Value;
                // A zero remainder takes the sign of the left side, so -4 % 2 is -0.
                return remainder == 0 && integerLeft.Value < 0 ? new NumberValue(-0.0) : new IntegerValue(remainder);
            }

            return new NumberValue(left.AsDouble() % right.AsDouble());
        }

        // As in JavaScript, the bitwise operators work on 32-bit integers (see ToInt32): 2147483648 | 0 is -2147483648.
        // Shift counts are taken modulo 32.

        public static IValue BitwiseAnd(IValue left, IValue right) =>
            Bitwise(left, right, (a, b) => a & b, (a, b) => a & b);

        public static IValue BitwiseOr(IValue left, IValue right) =>
            Bitwise(left, right, (a, b) => a | b, (a, b) => a | b);

        public static IValue BitwiseXor(IValue left, IValue right) =>
            Bitwise(left, right, (a, b) => a ^ b, (a, b) => a ^ b);

        public static IValue ShiftLeft(IValue left, IValue right) =>
            Bitwise(left, right, (a, b) => BigIntOperations.Shift(a, b, left: true), (a, b) => a << b);

        public static IValue ShiftRight(IValue left, IValue right) =>
            Bitwise(left, right, (a, b) => BigIntOperations.Shift(a, b, left: false), (a, b) => a >> b);

        private static IValue Bitwise(IValue left, IValue right, Func<BigInteger, BigInteger, BigInteger> bigints,
            Func<int, int, int> numbers)
        {
            (left, right) = NumericOperands(left, right);
            return BigIntOperations.Binary(left, right, bigints) ?? new IntegerValue(numbers(ToInt32(left), ToInt32(right)));
        }

        /// <summary>
        /// <c>&gt;&gt;&gt;</c>: like <c>&gt;&gt;</c>, but the left side is read as unsigned, so the result is never negative:
        /// <c>-1 &gt;&gt;&gt; 0</c> is <c>4294967295</c>.
        /// </summary>
        public static IValue UnsignedShiftRight(IValue left, IValue right)
        {
            (left, right) = NumericOperands(left, right);
            if (left is BigIntValue || right is BigIntValue)
                throw new ScriptException(new ErrorValue("TypeError", "BigInts have no unsigned right shift, use >> instead"));
            return new IntegerValue((uint)ToInt32(left) >> (ToInt32(right) & 31));
        }

        /// <summary><c>**</c> and <c>Math.pow</c>. Integer powers stay integers unless they overflow or the exponent is negative.</summary>
        public static IValue Power(IValue baseValue, IValue exponent)
        {
            (baseValue, exponent) = NumericOperands(baseValue, exponent);
            if (BigIntOperations.Binary(baseValue, exponent, BigIntOperations.Power) is IValue big) return big;

            if (baseValue is IntegerValue integerBase && exponent is IntegerValue integerExponent && integerExponent.Value >= 0)
            {
                try
                {
                    long result = 1, factor = integerBase.Value;
                    for (long remaining = integerExponent.Value; remaining > 0; remaining >>= 1)
                    {
                        if ((remaining & 1) == 1) result = checked(result * factor);
                        if (remaining > 1) factor = checked(factor * factor);
                    }
                    return FromLong(result);
                }
                catch (OverflowException)
                {
                    // Fall through to floating point.
                }
            }

            double @base = baseValue.AsDouble(), power = exponent.AsDouble();
            if (Realm.Current.IsStandards) return new NumberValue(StandardsMath.Power(@base, power));
            return new NumberValue(double.IsInfinity(power) && Math.Abs(@base) == 1 ? double.NaN : Math.Pow(@base, power));
        }

        /// <summary>What <c>typeof</c> gives for a value.</summary>
        public static string TypeOf(IValue value) => value switch
        {
            IntegerValue or NumberValue => "number",
            StringValue or CharacterValue => "string",
            BooleanValue => "boolean",
            UndefinedValue => "undefined",
            IFunction => "function",
            SymbolValue => "symbol",
            BigIntValue => "bigint",
            _ => "object",
        };

        /// <summary>
        /// <c>key in obj</c>. A list has its indexes and <c>length</c>. An object or function has the property if it, or
        /// an object on its prototype chain, has it as its own, even when its value is <c>undefined</c>. Anything else
        /// has a property if reading it gives something other than <c>undefined</c>.
        /// </summary>
        public static bool In(IValue key, IValue obj)
        {
            if (obj is ProxyValue proxy) return proxy.Has(key);

            if (obj is NullValue or UndefinedValue or IntegerValue or NumberValue or StringValue or CharacterValue or BooleanValue)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot use 'in' operator to search for '{key.AsString()}' in {ValueFormatter.FormatNested(obj)}"));

            if (obj is ListValue list)
            {
                if (list.IsExotic)
                    return list.GetOwnDescriptor(key) is not null ||
                        PropertyAccess.IsObject(list.ArrayPrototype) && In(key, list.ArrayPrototype);
                if (PropertyAccess.IndexedKey(list, key) is IntegerValue index)
                    return list.HasIndex(index.Value) || In(ObjectOperations.ToPropertyKey(index), Realm.Current.ArrayPrototype);
            }

            for (IValue current = obj; ;)
            {
                if (Realm.Current.IsStandards)
                {
                    if (current is ProxyValue nested) return nested.Has(key);
                    if (current is ModuleNamespaceValue { IsStandard: true } module) return module.Has(key);
                    if (current is ListValue { IsExotic: true } array)
                    {
                        if (array.GetOwnDescriptor(key) is not null) return true;
                        current = array.ArrayPrototype;
                        continue;
                    }
                    if (current is TypedArrayValue { IsExotic: true } typed) return typed.HasProperty(key);
                    if (ObjectOperations.Store(current) is ObjectValue store)
                    {
                        if (store.HasOwn(key)) return true;
                        current = store.Prototype;
                        continue;
                    }
                }
                switch (current)
                {
                    case ObjectValue owner:
                        if (owner.HasOwn(key)) return true;
                        current = owner.Prototype;
                        break;
                    case FunctionValue function:
                        if (function.OwnPropertyStore.HasOwn(key)) return true;
                        current = function.OwnPropertyStore.Prototype;
                        break;
                    case NullValue or UndefinedValue:
                        return false;
                    default:
                        return current[key] is not UndefinedValue;
                }
            }
        }

        /// <summary><c>value instanceof type</c>: see <see cref="InstanceOf"/>.</summary>
        public static bool InstanceOf(IValue value, IValue type)
        {
            // A class or object can decide for itself with a [Symbol.hasInstance] method.
            if (PropertyAccess.IsObject(type))
            {
                IValue method = type[SymbolValue.HasInstance];
                if (method is IFunction custom) return custom.Call(type, new[] { value }).AsBool();
                if (!IsNullish(method)) throw new ScriptException(new ErrorValue("TypeError", "Symbol.hasInstance is not callable"));
            }

            if (Realm.Current.IsStandards && type is IFunction) return OrdinaryHasInstance(type, value);

            switch (type)
            {
                case NativeFunction native when !Realm.Current.IsStandards || native.PrototypeObject is null:
                    return native.InstanceTest?.Invoke(value) ?? false;
                case BoundFunction bound:
                    return InstanceOf(value, bound.Target);
                case IFunction function:
                    if (!PropertyAccess.IsObject(value)) return false;
                    IValue prototype = function[new StringValue("prototype")];
                    if (!PropertyAccess.IsObject(prototype))
                        throw new ScriptException(new ErrorValue("TypeError", function is FunctionValue legacy
                            ? $"{legacy.Describe()} has no prototype, so it can't be used with instanceof"
                            : "Function has a non-object prototype in instanceof"));
                    for (IValue current = PropertyAccess.PrototypeOf(value); PropertyAccess.IsObject(current); current = PropertyAccess.PrototypeOf(current))
                        if (ReferenceEquals(current, prototype)) return true;
                    return false;
                default:
                    throw new ScriptException(new ErrorValue("TypeError", $"Right-hand side of 'instanceof' is not callable: {ValueFormatter.FormatNested(type)}"));
            }
        }

        internal static bool OrdinaryHasInstance(IValue target, IValue value)
        {
            if (target is not IFunction function) return false;
            if (function is BoundFunction bound) return InstanceOf(value, bound.Target);
            if (!PropertyAccess.IsObject(value)) return false;
            IValue prototype = PropertyAccess.Get(function, new StringValue("prototype"), function);
            if (!PropertyAccess.IsObject(prototype))
                throw new ScriptException(new ErrorValue("TypeError", "Function has a non-object prototype in instanceof"));
            for (IValue current = PropertyAccess.PrototypeOf(value); PropertyAccess.IsObject(current); current = PropertyAccess.PrototypeOf(current))
                if (ReferenceEquals(current, prototype)) return true;
            return false;
        }

        /// <summary>
        /// <c>delete obj[key]</c>. An object loses the property. A list element becomes <c>undefined</c>, as JavaScript
        /// leaves a hole, and the list keeps its length. Other values have no properties that can be removed, so it gives
        /// <c>true</c> only if there was nothing there. Deleting from <c>null</c> or <c>undefined</c> is a TypeError.
        /// </summary>
        public static bool Delete(IValue obj, IValue key)
        {
            switch (obj)
            {
                case ProxyValue proxy:
                    if (proxy.Delete(key)) return true;
                    if (Realm.Current.IsStandards) return false;
                    throw new ScriptException(new ErrorValue("TypeError", $"'deleteProperty' on proxy: trap returned false for '{key}'"));
                case NullValue or UndefinedValue:
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot convert {obj} to object"));
                // Removed directly, so a getter or setter goes too, rather than the setter being called.
                case IPropertyHolder holder:
                    holder.DeleteOwn(key);
                    return true;
                case ListValue { IsExotic: true } exotic:
                    return exotic.TryDelete(key);
                case ListValue list when key is IntegerValue index:
                    if (Realm.Current.IsStandards) return list.DeleteIndex(index.Value);
                    if (index.Value >= 0 && index.Value < list.Length)
                    {
                        list.CheckChange(adds: false, removes: true, writes: true);
                        list[(int)index.Value] = UndefinedValue.Instance;
                    }
                    return true;
                default:
                    return obj[key] is UndefinedValue;
            }
        }

        // As in JavaScript, && and || return one of their operands rather than a boolean: && the left when it's falsy,
        // otherwise the right; || the left when it's truthy, otherwise the right.
        public static IValue LogicalAnd(IValue left, IValue right) => left.AsBool() ? right : left;
        public static IValue LogicalOr(IValue left, IValue right) => left.AsBool() ? left : right;

        /// <summary>Whether a value is <c>null</c> or <c>undefined</c>, which <c>??</c> and <c>?.</c> test for.</summary>
        public static bool IsNullish(IValue value) => value is NullValue or UndefinedValue;

        public static IValue Equal(IValue left, IValue right) => BooleanValue.From(LooselyEquals(left, right));

        public static IValue NotEqual(IValue left, IValue right) => BooleanValue.From(!LooselyEquals(left, right));

        public static IValue StrictEqual(IValue left, IValue right) => BooleanValue.From(StrictlyEquals(left, right));

        public static IValue StrictNotEqual(IValue left, IValue right) => BooleanValue.From(!StrictlyEquals(left, right));

        public static IValue LessThan(IValue left, IValue right) => BooleanValue.From(Compare(left, right) < 0);

        public static IValue LessThanOrEqual(IValue left, IValue right) => BooleanValue.From(Compare(left, right) <= 0);

        public static IValue GreaterThan(IValue left, IValue right) => BooleanValue.From(Compare(left, right) > 0);

        public static IValue GreaterThanOrEqual(IValue left, IValue right) => BooleanValue.From(Compare(left, right) >= 0);

        private enum Kind { Number, String, Boolean, Null, Undefined, Object, BigInt, Symbol }

        // Characters behave as one-character strings, so "abc"[0] == "a".
        private static IValue Normalise(IValue value) => value is CharacterValue character ? new StringValue(character.Value.ToString()) : value;

        private static Kind KindOf(IValue value) => value switch
        {
            IntegerValue or NumberValue => Kind.Number,
            StringValue => Kind.String,
            BooleanValue => Kind.Boolean,
            NullValue => Kind.Null,
            UndefinedValue => Kind.Undefined,
            BigIntValue => Kind.BigInt,
            SymbolValue => Kind.Symbol,
            _ => Kind.Object,
        };

        /// <summary>
        /// <c>===</c>, as in JavaScript: the same kind and the same value, without converting either side. Integers and
        /// numbers are one kind (<c>1 === 1.0</c>), NaN equals nothing, and objects, lists, functions and dates are only
        /// equal to themselves.
        /// </summary>
        internal static bool StrictlyEquals(IValue left, IValue right)
        {
            left = Normalise(left);
            right = Normalise(right);
            if (KindOf(left) != KindOf(right)) return false;

            return KindOf(left) switch
            {
                Kind.Number => left is IntegerValue integerLeft && right is IntegerValue integerRight
                    ? integerLeft.Value == integerRight.Value
                    : left.AsDouble() == right.AsDouble(),
                Kind.String => ((StringValue)left).Value == ((StringValue)right).Value,
                Kind.Boolean => ((BooleanValue)left).Value == ((BooleanValue)right).Value,
                Kind.Null or Kind.Undefined => true,
                _ => left.Equals(right),
            };
        }

        /// <summary>
        /// <c>Object.is</c>: like <see cref="StrictlyEquals"/>, except that NaN equals NaN, and 0 and -0 differ.
        /// </summary>
        internal static bool SameValue(IValue left, IValue right) =>
            left is NumberValue { Value: 0 } || right is NumberValue { Value: 0 }
                ? left is IntegerValue or NumberValue && right is IntegerValue or NumberValue
                  && double.IsNegative(left.AsDouble()) == double.IsNegative(right.AsDouble()) && left.AsDouble() == right.AsDouble()
                : SameValueZero(left, right);

        /// <summary>Like <see cref="StrictlyEquals"/>, except that NaN equals NaN, as JavaScript's <c>includes</c> compares.</summary>
        internal static bool SameValueZero(IValue left, IValue right) =>
            StrictlyEquals(left, right) || (IsNaN(left) && IsNaN(right));

        private static bool IsNaN(IValue value) => value is NumberValue number && double.IsNaN(number.Value);

        /// <summary>
        /// <c>==</c>, following JavaScript's IsLooselyEqual: values of the same kind compare strictly; <c>null</c> and
        /// <c>undefined</c> equal each other and nothing else; a number and text compare as numbers (<c>1 == "1"</c>);
        /// <c>true</c>/<c>false</c> compare as 1/0; and an object compared with a number or text is first converted to
        /// text (a list to its elements joined with commas, so <c>[1, 2] == "1,2"</c>).
        /// </summary>
        internal static bool LooselyEquals(IValue left, IValue right)
        {
            left = Normalise(left);
            right = Normalise(right);
            Kind leftKind = KindOf(left), rightKind = KindOf(right);

            if (leftKind == rightKind) return StrictlyEquals(left, right);

            bool leftNullish = leftKind is Kind.Null or Kind.Undefined, rightNullish = rightKind is Kind.Null or Kind.Undefined;
            if (leftNullish || rightNullish) return leftNullish && rightNullish;

            if (leftKind == Kind.Boolean) return LooselyEquals(ToArithmetic(left), right);
            if (rightKind == Kind.Boolean) return LooselyEquals(left, ToArithmetic(right));

            if (leftKind == Kind.Number && rightKind == Kind.String) return StrictlyEquals(left, ToArithmetic(right));
            if (leftKind == Kind.String && rightKind == Kind.Number) return StrictlyEquals(ToArithmetic(left), right);

            if (leftKind == Kind.Object) return LooselyEquals(Conversions.ToPrimitive(left, PrimitiveHint.Default), right);
            if (rightKind == Kind.Object) return LooselyEquals(left, Conversions.ToPrimitive(right, PrimitiveHint.Default));
            if (left is BigIntValue bigLeft) return BigIntOperations.LooselyEquals(bigLeft, right);
            if (right is BigIntValue bigRight) return BigIntOperations.LooselyEquals(bigRight, left);

            return false;
        }

        private static int? Compare(IValue left, IValue right)
        {
            // Objects become primitives first, numbers if they can: an object with valueOf compares by it.
            left = Conversions.ToPrimitive(left, PrimitiveHint.Number);
            right = Conversions.ToPrimitive(right, PrimitiveHint.Number);

            // Characters compare as one-character strings, so 'a' < "b", as they do for ==.
            left = Normalise(left);
            right = Normalise(right);
            if (left is StringValue stringLeft && right is StringValue stringRight)
                return string.CompareOrdinal(stringLeft.Value, stringRight.Value);

            if (left is BigIntValue && right is StringValue rightText)
                return BigIntConstructor.Parse(rightText.Value) is BigInteger parsed ? BigIntOperations.Compare(left, new BigIntValue(parsed)) : null;
            if (right is BigIntValue && left is StringValue leftText)
                return BigIntConstructor.Parse(leftText.Value) is BigInteger parsed ? BigIntOperations.Compare(new BigIntValue(parsed), right) : null;
            (left, right) = NumericOperands(left, right);
            if (left is BigIntValue || right is BigIntValue) return BigIntOperations.Compare(left, right);
            double x = left.AsDouble(), y = right.AsDouble();
            return double.IsNaN(x) || double.IsNaN(y) ? null : x.CompareTo(y);
        }

        /// <summary>
        /// Converts an operand for arithmetic as JavaScript's ToNumber does: numbers are unchanged, a date is its time
        /// value, <c>true</c>/<c>false</c> are 1/0, <c>null</c> is 0, text is parsed (<c>"5"</c> is 5, <c>""</c> is 0,
        /// <c>"a"</c> is NaN), and anything else, including <c>undefined</c>, is NaN. Whole results are integers.
        /// </summary>
        internal static IValue ToArithmetic(IValue value) => value switch
        {
            IntegerValue or NumberValue => value,
            DateValue date when !Realm.Current.IsStandards => date.TimeValue,
            BooleanValue boolean => new IntegerValue(boolean.Value ? 1 : 0),
            NullValue => new IntegerValue(0),
            StringValue text => FromDouble(StringToNumber(text.Value)),
            CharacterValue character => FromDouble(StringToNumber(character.Value.ToString())),
            // As in JavaScript, a BigInt never quietly becomes a number: 1n + 1 and Math.abs(1n) are errors.
            BigIntValue => throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a BigInt value to a number")),
            SymbolValue => throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a Symbol value to a number")),
            // An object becomes a primitive first: +[] is 0, +[5] is 5, and valueOf() can give a number.
            _ when PropertyAccess.IsObject(value) => ToArithmetic(Conversions.ToPrimitive(value, PrimitiveHint.Number)),
            _ => new NumberValue(double.NaN),
        };

        /// <summary>
        /// JavaScript's ToInt32, which the bitwise operators apply to their operands: the number truncated, with NaN and
        /// infinities as 0, then wrapped into the 32-bit signed range (modulo 2³²).
        /// </summary>
        internal static int ToInt32(IValue value) => ToArithmetic(value) switch
        {
            IntegerValue integer => unchecked((int)integer.Value),
            NumberValue number when double.IsFinite(number.Value) => unchecked((int)(long)(Math.Truncate(number.Value) % 4294967296.0)),
            _ => 0,
        };

        /// <summary>A whole number: truncated, with NaN and infinities as 0.</summary>
        internal static long ToInteger(IValue value) => ToArithmetic(value) switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number when double.IsFinite(number.Value) => (long)Math.Truncate(number.Value),
            _ => 0,
        };

        internal static double ToIntegerOrInfinity(IValue value)
        {
            double number = ToArithmetic(value).AsDouble();
            return double.IsNaN(number) || number == 0 ? 0 : Math.Truncate(number);
        }

        /// <summary>
        /// Applies an arithmetic operator: on integers if both sides are integers, otherwise on numbers. An integer
        /// result outside the safe integer range becomes a number, rounded as JavaScript (which only has numbers) would.
        /// </summary>
        private static IValue Arithmetic(IValue left, IValue right, Func<long, long, long> integers, Func<double, double, double> numbers)
        {
            left = ToArithmetic(left);
            right = ToArithmetic(right);
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                try { return FromLong(integers(integerLeft.Value, integerRight.Value)); }
                catch (OverflowException) { return new NumberValue(numbers(integerLeft.Value, integerRight.Value)); }
            }
            return new NumberValue(numbers(left.AsDouble(), right.AsDouble()));
        }

        /// <summary>
        /// The largest integer an <see cref="IntegerValue"/> holds, 2⁵³. Every integer up to it is exactly a double, so
        /// integers behave exactly as JavaScript's numbers; beyond it, values are numbers, and round as doubles do.
        /// </summary>
        internal const long MaxExactInteger = 9007199254740992;

        /// <summary>A whole number within the exact range as an integer, anything else (including -0) as a number.</summary>
        internal static IValue FromDouble(double value) =>
            double.IsFinite(value) && value == Math.Floor(value) && Math.Abs(value) <= MaxExactInteger && !(value == 0 && double.IsNegative(value))
                ? new IntegerValue((long)value)
                : new NumberValue(value);

        /// <summary>An integer result: an <see cref="IntegerValue"/> within the exact range, otherwise the nearest number.</summary>
        internal static IValue FromLong(long value) =>
            value >= -MaxExactInteger && value <= MaxExactInteger ? new IntegerValue(value) : new NumberValue(value);

        private static readonly System.Text.RegularExpressions.Regex decimalText = new System.Text.RegularExpressions.Regex(
            @"\A[+-]?([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// Parses text as JavaScript's StringToNumber does: surrounding whitespace is ignored, empty text is 0, and
        /// <c>0x</c>/<c>0o</c>/<c>0b</c> prefixes and <c>Infinity</c> are understood. Anything else that isn't a number is NaN.
        /// </summary>
        internal static double StringToNumber(string text)
        {
            text = TrimNumericText(text);
            if (text.Length == 0) return 0;

            switch (text)
            {
                case "Infinity": case "+Infinity": return double.PositiveInfinity;
                case "-Infinity": return double.NegativeInfinity;
            }

            if (text.Length > 2 && text[0] == '0' && "xXoObB".IndexOf(text[1]) >= 0)
            {
                return BigIntConstructor.Parse(text) is BigInteger integer ? NumberValue.RoundBinaryInteger(integer) : double.NaN;
            }

            return decimalText.IsMatch(text)
                ? double.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
                : double.NaN;
        }

        internal static string TrimNumericText(string text) => TrimWhitespace(text, leading: true, trailing: true);

        internal static string TrimWhitespace(string text, bool leading, bool trailing)
        {
            bool IsSpace(char character) => EcmaLexicalReader.IsWhiteSpace(character) || SourceText.IsLineTerminator(character);
            int start = 0, end = text.Length;
            if (leading)
                while (start < end && IsSpace(text[start])) start++;
            if (trailing)
                while (end > start && IsSpace(text[end - 1])) end--;
            return text[start..end];
        }

        internal static IValue ToNumeric(IValue value)
        {
            IValue primitive = Conversions.ToPrimitive(value, PrimitiveHint.Number);
            return primitive is BigIntValue ? primitive : ToArithmetic(primitive);
        }

        private static (IValue Left, IValue Right) NumericOperands(IValue left, IValue right) => (ToNumeric(left), ToNumeric(right));

        public static long AsLong(this IValue value)
        {
            if (value is DateValue date) return (long)date.Time;

            if (value is IntegerValue integerValue)
                return integerValue.Value;

            if(value is NumberValue numberValue)
                return (long)numberValue.Value;

            if (value is BooleanValue booleanValue)
                return booleanValue.Value ? 1 : 0;

            if (value is NullValue nullValue)
                return 0;

            return ToInteger(value);
        }

        public static double AsDouble(this IValue value)
        {
            if (value is DateValue date) return date.Time;

            if (value is IntegerValue integerValue)
                return integerValue.Value;

            if (value is NumberValue numberValue)
                return numberValue.Value;

            if (value is BooleanValue booleanValue)
                return booleanValue.Value ? 1 : 0;

            if (value is NullValue nullValue)
                return 0;

            IValue number = ToArithmetic(value);
            return number is IntegerValue integer ? integer.Value : ((NumberValue)number).Value;
        }

        public static bool AsBool(this IValue value)
        {
            if (value is IntegerValue integerValue)
                return integerValue.Value != 0;

            if (value is NumberValue numberValue)
                return numberValue.Value != 0 && !double.IsNaN(numberValue.Value);

            if (value is BooleanValue booleanValue)
                return booleanValue.Value;

            if (value is NullValue || value is UndefinedValue)
                return false;

            if (value is StringValue stringValue)
                return stringValue.Value.Length > 0;

            if (value is BigIntValue big)
                return !big.Value.IsZero;

            // Objects, lists, functions and characters are truthy.
            return true;
        }

        public static string AsString(this IValue value)
        {
            if (value is IntegerValue integerValue)
                return integerValue.ToString();

            if (value is NumberValue numberValue)
                return NumberValue.Format(numberValue.Value);

            if (value is BooleanValue booleanValue)
                return booleanValue.Value ? "true" : "false";

            if (value is NullValue)
                return "null";

            if (value is UndefinedValue)
                return "undefined";

            if (value is StringValue stringValue)
                return stringValue.Value;

            if (value is CharacterValue characterValue)
                return characterValue.Value.ToString();

            if (value is BigIntValue big)
                return big.Digits;

            // As in JavaScript, a symbol only becomes text when asked explicitly: String(s) or s.toString().
            if (value is SymbolValue)
                throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a Symbol value to a string"));

            // An object becomes text through its toString (or Symbol.toPrimitive, or valueOf), as in JavaScript: a list is
            // its items joined with commas, a plain object "[object Object]", an error "Name: message".
            if (PropertyAccess.IsObject(value))
                return Conversions.ToPrimitive(value, PrimitiveHint.String).AsString();

            return value.ToString() ?? "";
        }
    }
}
