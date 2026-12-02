using Mellow.Script.Builtins;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators
{
    public static class Operations
    {
        public static IValue Negative(IValue value)
        {
            if (value is BigIntValue big) return new BigIntValue(-big.Value);
            value = ToArithmetic(value);
            // -long.MinValue doesn't fit in an integer.
            return value is IntegerValue integer && integer.Value != long.MinValue
                ? new IntegerValue(-integer.Value)
                : new NumberValue(-value.AsDouble());
        }

        public static IValue Positive(IValue value) => ToArithmetic(value);

        public static IValue BitwiseNot(IValue value) => value is BigIntValue big ? new BigIntValue(-big.Value - 1) : new IntegerValue(~ToInteger(value));

        public static IValue LogicalNot(IValue value)
        {
            return BooleanValue.From(!value.AsBool());
        }

        public static IValue Add(IValue left, IValue right)
        {
            if (left is StringValue || right is StringValue || left is CharacterValue || right is CharacterValue || left is DateValue || right is DateValue)
                return new StringValue(left.AsString() + right.AsString());

            // Lists, objects and functions join as text too, as in JavaScript.
            if (left is ListValue or ObjectValue or IFunction || right is ListValue or ObjectValue or IFunction)
                return new StringValue(left.AsString() + right.AsString());

            return BigIntOperations.Binary(left, right, (a, b) => a + b)
                ?? Arithmetic(left, right, (a, b) => checked(a + b), (a, b) => a + b);
        }

        public static IValue Subtract(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => a - b) ?? Arithmetic(left, right, (a, b) => checked(a - b), (a, b) => a - b);

        public static IValue Multiply(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => a * b) ?? Arithmetic(left, right, (a, b) => checked(a * b), (a, b) => a * b);

        /// <summary>
        /// Dividing integers gives an integer when the result is exact (<c>6 / 2</c> is 3) and a number otherwise
        /// (<c>7 / 2</c> is 3.5), so results match JavaScript's. Dividing by zero gives Infinity, -Infinity or NaN, as in
        /// JavaScript, rather than an error.
        /// </summary>
        public static IValue Divide(IValue left, IValue right)
        {
            // BigInt division truncates, as in JavaScript.
            if (BigIntOperations.Binary(left, right, BigIntOperations.Divide) is IValue big) return big;
            left = ToArithmetic(left);
            right = ToArithmetic(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                long dividend = integerLeft.Value, divisor = integerRight.Value;
                if (divisor == 0) return new NumberValue(dividend / 0.0);
                // long.MinValue / -1 doesn't fit in an integer.
                if (divisor == -1 && dividend == long.MinValue) return new NumberValue(-(double)dividend);
                return dividend % divisor == 0 ? new IntegerValue(dividend / divisor) : new NumberValue((double)dividend / divisor);
            }

            return new NumberValue(left.AsDouble() / right.AsDouble());
        }

        /// <summary>The remainder, with the sign of the left side, as in JavaScript. A remainder after dividing by zero is NaN.</summary>
        public static IValue Modulo(IValue left, IValue right)
        {
            if (BigIntOperations.Binary(left, right, BigIntOperations.Remainder) is IValue big) return big;
            left = ToArithmetic(left);
            right = ToArithmetic(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                if (integerRight.Value == 0) return new NumberValue(double.NaN);
                // Any integer % -1 is 0, and long.MinValue % -1 would overflow.
                if (integerRight.Value == -1) return new IntegerValue(0);
                return new IntegerValue(integerLeft.Value % integerRight.Value);
            }

            return new NumberValue(left.AsDouble() % right.AsDouble());
        }

        public static IValue BitwiseAnd(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => a & b) ?? new IntegerValue(ToInteger(left) & ToInteger(right));

        public static IValue BitwiseOr(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => a | b) ?? new IntegerValue(ToInteger(left) | ToInteger(right));

        public static IValue BitwiseXor(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => a ^ b) ?? new IntegerValue(ToInteger(left) ^ ToInteger(right));

        public static IValue ShiftLeft(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => BigIntOperations.Shift(a, b, left: true)) ?? new IntegerValue(ToInteger(left) << (int)ToInteger(right));

        public static IValue ShiftRight(IValue left, IValue right) =>
            BigIntOperations.Binary(left, right, (a, b) => BigIntOperations.Shift(a, b, left: false)) ?? new IntegerValue(ToInteger(left) >> (int)ToInteger(right));

        /// <summary>
        /// <c>&gt;&gt;&gt;</c>. Unlike the other bitwise operators, which work on 64-bit integers, this one works on 32 bits as
        /// in JavaScript, because the point of it is a non-negative result: <c>-1 &gt;&gt;&gt; 0</c> is <c>4294967295</c>.
        /// The left side is taken modulo 2³² and the shift count modulo 32.
        /// </summary>
        public static IValue UnsignedShiftRight(IValue left, IValue right) => left is BigIntValue || right is BigIntValue
            ? throw new ScriptException(new ErrorValue("TypeError", "BigInts have no unsigned right shift, use >> instead"))
            :
            new IntegerValue((uint)ToInteger(left) >> (int)(ToInteger(right) & 31));

        /// <summary><c>**</c> and <c>Math.pow</c>. Integer powers stay integers unless they overflow or the exponent is negative.</summary>
        public static IValue Power(IValue baseValue, IValue exponent)
        {
            if (BigIntOperations.Binary(baseValue, exponent, BigIntOperations.Power) is IValue big) return big;
            baseValue = ToArithmetic(baseValue);
            exponent = ToArithmetic(exponent);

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
                    return new IntegerValue(result);
                }
                catch (OverflowException)
                {
                    // Fall through to floating point.
                }
            }

            return new NumberValue(Math.Pow(baseValue.AsDouble(), exponent.AsDouble()));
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
        /// <c>key in obj</c>. A list has its indexes and <c>length</c>; anything else has a property if reading it gives
        /// something other than <c>undefined</c> (objects can't hold <c>undefined</c>: setting it removes the property).
        /// </summary>
        public static bool In(IValue key, IValue obj)
        {
            if (obj is ProxyValue proxy) return proxy.Has(key);

            if (obj is NullValue or UndefinedValue or IntegerValue or NumberValue or StringValue or CharacterValue or BooleanValue)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot use 'in' operator to search for '{key.AsString()}' in {ValueFormatter.FormatNested(obj)}"));

            if (obj is ListValue list)
            {
                if (key is StringValue text && long.TryParse(text.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long parsed))
                    key = new IntegerValue(parsed);
                if (key is IntegerValue index) return index.Value >= 0 && index.Value < list.Length;
            }

            return obj[key] is not UndefinedValue;
        }

        /// <summary><c>value instanceof type</c>: see <see cref="InstanceOf"/>.</summary>
        public static bool InstanceOf(IValue value, IValue type)
        {
            switch (type)
            {
                case NativeFunction native:
                    return native.InstanceTest?.Invoke(value) ?? false;
                case FunctionValue function:
                    if (function.PrototypeObject is not ObjectValue prototype)
                        throw new ScriptException(new ErrorValue("TypeError", $"{function.Describe()} has no prototype, so it can't be used with instanceof"));
                    for (IValue current = PropertyAccess.PrototypeOf(value); current is ObjectValue owner; current = owner.Prototype)
                        if (ReferenceEquals(owner, prototype)) return true;
                    return false;
                case IFunction:
                    return false;
                default:
                    throw new ScriptException(new ErrorValue("TypeError", $"Right-hand side of 'instanceof' is not callable: {ValueFormatter.FormatNested(type)}"));
            }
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
                    return proxy.Delete(key);
                case NullValue or UndefinedValue:
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot convert {obj} to object"));
                // Removed directly, so a getter or setter goes too, rather than the setter being called.
                case IPropertyHolder holder:
                    holder.DeleteOwn(key);
                    return true;
                case ListValue list when key is IntegerValue index:
                    if (index.Value >= 0 && index.Value < list.Length) list[(int)index.Value] = UndefinedValue.Instance;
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

        private static bool IsNumeric(IValue value) => value is IntegerValue || value is NumberValue;

        private enum Kind { Number, String, Boolean, Null, Undefined, Object, BigInt }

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
            // A symbol only equals itself, and isn't converted to compare with anything else.
            if (left is SymbolValue || right is SymbolValue) return ReferenceEquals(left, right);

            left = Normalise(left);
            right = Normalise(right);
            if (left is BigIntValue bigLeft && right is not (ObjectValue or ListValue)) return BigIntOperations.LooselyEquals(bigLeft, right);
            if (right is BigIntValue bigRight && left is not (ObjectValue or ListValue)) return BigIntOperations.LooselyEquals(bigRight, left);
            Kind leftKind = KindOf(left), rightKind = KindOf(right);

            if (leftKind == rightKind) return StrictlyEquals(left, right);

            bool leftNullish = leftKind is Kind.Null or Kind.Undefined, rightNullish = rightKind is Kind.Null or Kind.Undefined;
            if (leftNullish || rightNullish) return leftNullish && rightNullish;

            if (leftKind == Kind.Boolean) return LooselyEquals(ToArithmetic(left), right);
            if (rightKind == Kind.Boolean) return LooselyEquals(left, ToArithmetic(right));

            if (leftKind == Kind.Number && rightKind == Kind.String) return StrictlyEquals(left, ToArithmetic(right));
            if (leftKind == Kind.String && rightKind == Kind.Number) return StrictlyEquals(ToArithmetic(left), right);

            if (leftKind == Kind.Object && rightKind is Kind.Number or Kind.String) return LooselyEquals(ToPrimitive(left), right);
            if (rightKind == Kind.Object && leftKind is Kind.Number or Kind.String) return LooselyEquals(left, ToPrimitive(right));

            return false;
        }

        /// <summary>
        /// An object as text for <c>==</c>, as JavaScript's ToPrimitive gives it: a list's elements joined with commas
        /// (<c>null</c> and <c>undefined</c> as empty), a plain object as <c>[object Object]</c>, and anything else
        /// (dates, errors, regular expressions) as its <c>toString()</c>.
        /// </summary>
        private static StringValue ToPrimitive(IValue value) => value switch
        {
            ListValue list => new StringValue(string.Join(",", list.Items.Select(item => item is NullValue or UndefinedValue ? "" : ToPrimitiveText(item)))),
            ObjectValue => new StringValue("[object Object]"),
            External.ObjectWrapper wrapper => new StringValue(wrapper.Instance.ToString() ?? ""),
            _ => new StringValue(value.AsString()),
        };

        private static string ToPrimitiveText(IValue value) => KindOf(Normalise(value)) == Kind.Object ? ToPrimitive(value).Value : Normalise(value).AsString();

        internal static int Compare(IValue left, IValue right)
        {
            // Characters compare as one-character strings, so 'a' < "b", as they do for ==.
            left = Normalise(left);
            right = Normalise(right);
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is BigIntValue || right is BigIntValue)
                return BigIntOperations.Compare(left, right) ?? 1;

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return integerLeft.Value.CompareTo(integerRight.Value);

            if (IsNumeric(left) && IsNumeric(right))
                return left.AsDouble().CompareTo(right.AsDouble());

            if (left is StringValue stringLeft && right is StringValue stringRight)
                return string.CompareOrdinal(stringLeft.Value, stringRight.Value);


            throw new Exception($"Cannot compare {left} and {right}");
        }

        /// <summary>
        /// Converts an operand for arithmetic as JavaScript's ToNumber does: numbers are unchanged, a date is its time
        /// value, <c>true</c>/<c>false</c> are 1/0, <c>null</c> is 0, text is parsed (<c>"5"</c> is 5, <c>""</c> is 0,
        /// <c>"a"</c> is NaN), and anything else, including <c>undefined</c>, is NaN. Whole results are integers.
        /// </summary>
        internal static IValue ToArithmetic(IValue value) => value switch
        {
            IntegerValue or NumberValue => value,
            DateValue date => date.TimeValue,
            BooleanValue boolean => new IntegerValue(boolean.Value ? 1 : 0),
            NullValue => new IntegerValue(0),
            StringValue text => FromDouble(StringToNumber(text.Value)),
            CharacterValue character => FromDouble(StringToNumber(character.Value.ToString())),
            // As in JavaScript, a BigInt never quietly becomes a number: 1n + 1 and Math.abs(1n) are errors.
            BigIntValue => throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a BigInt value to a number")),
            _ => new NumberValue(double.NaN),
        };

        /// <summary>An operand as a whole number for bitwise operators: truncated, with NaN and infinities as 0, as in JavaScript.</summary>
        internal static long ToInteger(IValue value) => ToArithmetic(value) switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number when double.IsFinite(number.Value) => (long)Math.Truncate(number.Value),
            _ => 0,
        };

        /// <summary>
        /// Applies an arithmetic operator: on integers if both sides are integers, otherwise on numbers. An integer
        /// result that doesn't fit in 64 bits becomes a number rather than wrapping around, as JavaScript (which only
        /// has numbers) would compute it.
        /// </summary>
        private static IValue Arithmetic(IValue left, IValue right, Func<long, long, long> integers, Func<double, double, double> numbers)
        {
            left = ToArithmetic(left);
            right = ToArithmetic(right);
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                try { return new IntegerValue(integers(integerLeft.Value, integerRight.Value)); }
                catch (OverflowException) { return new NumberValue(numbers(integerLeft.Value, integerRight.Value)); }
            }
            return new NumberValue(numbers(left.AsDouble(), right.AsDouble()));
        }

        /// <summary>A whole number within the safe integer range as an integer, anything else as a number.</summary>
        private static IValue FromDouble(double value) =>
            double.IsFinite(value) && value == Math.Floor(value) && Math.Abs(value) <= 9007199254740992
                ? new IntegerValue((long)value)
                : new NumberValue(value);

        private static readonly System.Text.RegularExpressions.Regex decimalText = new System.Text.RegularExpressions.Regex(
            @"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// Parses text as JavaScript's StringToNumber does: surrounding whitespace is ignored, empty text is 0, and
        /// <c>0x</c>/<c>0o</c>/<c>0b</c> prefixes and <c>Infinity</c> are understood. Anything else that isn't a number is NaN.
        /// </summary>
        internal static double StringToNumber(string text)
        {
            text = text.Trim();
            if (text.Length == 0) return 0;

            switch (text)
            {
                case "Infinity": case "+Infinity": return double.PositiveInfinity;
                case "-Infinity": return double.NegativeInfinity;
            }

            if (text.Length > 2 && text[0] == '0' && "xXoObB".IndexOf(text[1]) >= 0)
            {
                int radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
                try { return Convert.ToInt64(text[2..], radix); }
                catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException) { return double.NaN; }
            }

            return decimalText.IsMatch(text)
                ? double.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
                : double.NaN;
        }

        /// <summary>
        /// A date as its time value (milliseconds since 1970, or NaN), as JavaScript converts dates for arithmetic and
        /// comparison. Other values are returned unchanged.
        /// </summary>
        internal static IValue ToNumeric(IValue value) => value is DateValue date ? date.TimeValue : value;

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

            return ToArithmetic(value) is IntegerValue integer ? integer.Value : ((NumberValue)ToArithmetic(value)).Value;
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
                return numberValue.ToString();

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

            if (value is DateValue dateValue)
                return dateValue.ToString();

            // An object, or an error made by a class, can say how it converts to text with a toString method.
            if (value is ObjectValue or ErrorValue { Prototype: ObjectValue }
                && value[new StringValue("toString")] is FunctionValue toString)
                return toString.Call(value, Array.Empty<IValue>()).AsString();

            if (value is ErrorValue errorValue)
                return errorValue.ToString();

            return value.ToString() ?? "";
        }
    }
}
