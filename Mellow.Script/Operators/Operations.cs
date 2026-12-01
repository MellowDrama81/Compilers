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
            value = ToArithmetic(value);
            return value is IntegerValue integer ? new IntegerValue(-integer.Value) : new NumberValue(-value.AsDouble());
        }

        public static IValue Positive(IValue value) => ToArithmetic(value);

        public static IValue BitwiseNot(IValue value) => new IntegerValue(~ToInteger(value));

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

            return Arithmetic(left, right, (a, b) => a + b, (a, b) => a + b);
        }

        public static IValue Subtract(IValue left, IValue right) => Arithmetic(left, right, (a, b) => a - b, (a, b) => a - b);


        public static IValue Multiply(IValue left, IValue right) => Arithmetic(left, right, (a, b) => a * b, (a, b) => a * b);

        /// <summary>
        /// Integers divide to an integer (rounding towards zero); otherwise the result is a number. Dividing by zero gives
        /// Infinity, -Infinity or NaN, as in JavaScript, rather than an error.
        /// </summary>
        public static IValue Divide(IValue left, IValue right)
        {
            left = ToArithmetic(left);
            right = ToArithmetic(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                return integerRight.Value == 0
                    ? new NumberValue(integerLeft.Value / 0.0)
                    : new IntegerValue(integerLeft.Value / integerRight.Value);
            }

            return new NumberValue(left.AsDouble() / right.AsDouble());
        }

        /// <summary>The remainder, with the sign of the left side, as in JavaScript. A remainder after dividing by zero is NaN.</summary>
        public static IValue Modulo(IValue left, IValue right)
        {
            left = ToArithmetic(left);
            right = ToArithmetic(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
            {
                return integerRight.Value == 0
                    ? new NumberValue(double.NaN)
                    : new IntegerValue(integerLeft.Value % integerRight.Value);
            }

            return new NumberValue(left.AsDouble() % right.AsDouble());
        }

        public static IValue BitwiseAnd(IValue left, IValue right) => new IntegerValue(ToInteger(left) & ToInteger(right));

        public static IValue BitwiseOr(IValue left, IValue right) => new IntegerValue(ToInteger(left) | ToInteger(right));

        public static IValue BitwiseXor(IValue left, IValue right) => new IntegerValue(ToInteger(left) ^ ToInteger(right));

        public static IValue ShiftLeft(IValue left, IValue right) => new IntegerValue(ToInteger(left) << (int)ToInteger(right));

        public static IValue ShiftRight(IValue left, IValue right) => new IntegerValue(ToInteger(left) >> (int)ToInteger(right));

        public static IValue LogicalAnd(IValue left, IValue right)
        {
            return BooleanValue.From(left.AsBool() && right.AsBool());
        }

        public static IValue LogicalOr(IValue left, IValue right)
        {
            return BooleanValue.From(left.AsBool() || right.AsBool());
        }

        public static IValue Equal(IValue left, IValue right) => BooleanValue.From(AreEqual(left, right));

        public static IValue NotEqual(IValue left, IValue right) => BooleanValue.From(!AreEqual(left, right));

        public static IValue LessThan(IValue left, IValue right) => BooleanValue.From(Compare(left, right) < 0);

        public static IValue LessThanOrEqual(IValue left, IValue right) => BooleanValue.From(Compare(left, right) <= 0);

        public static IValue GreaterThan(IValue left, IValue right) => BooleanValue.From(Compare(left, right) > 0);

        public static IValue GreaterThanOrEqual(IValue left, IValue right) => BooleanValue.From(Compare(left, right) >= 0);

        private static bool IsNumeric(IValue value) => value is IntegerValue || value is NumberValue;

        internal static bool AreEqual(IValue left, IValue right)
        {
            // 1 == 1.0
            if (IsNumeric(left) && IsNumeric(right))
                return left is IntegerValue integerLeft && right is IntegerValue integerRight
                    ? integerLeft.Value == integerRight.Value
                    : left.AsDouble() == right.AsDouble();

            return left.Equals(right);
        }

        internal static int Compare(IValue left, IValue right)
        {
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return integerLeft.Value.CompareTo(integerRight.Value);

            if (IsNumeric(left) && IsNumeric(right))
                return left.AsDouble().CompareTo(right.AsDouble());

            if (left is StringValue stringLeft && right is StringValue stringRight)
                return string.CompareOrdinal(stringLeft.Value, stringRight.Value);

            if (left is CharacterValue characterLeft && right is CharacterValue characterRight)
                return characterLeft.Value.CompareTo(characterRight.Value);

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
            _ => new NumberValue(double.NaN),
        };

        /// <summary>An operand as a whole number for bitwise operators: truncated, with NaN and infinities as 0, as in JavaScript.</summary>
        internal static long ToInteger(IValue value) => ToArithmetic(value) switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number when double.IsFinite(number.Value) => (long)Math.Truncate(number.Value),
            _ => 0,
        };

        /// <summary>Applies an arithmetic operator: on integers if both sides are integers, otherwise on numbers.</summary>
        private static IValue Arithmetic(IValue left, IValue right, Func<long, long, long> integers, Func<double, double, double> numbers)
        {
            left = ToArithmetic(left);
            right = ToArithmetic(right);
            return left is IntegerValue integerLeft && right is IntegerValue integerRight
                ? new IntegerValue(integers(integerLeft.Value, integerRight.Value))
                : new NumberValue(numbers(left.AsDouble(), right.AsDouble()));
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

            if (value is DateValue dateValue)
                return dateValue.ToString();

            if (value is ErrorValue errorValue)
                return errorValue.ToString();

            return value.ToString() ?? "";
        }
    }
}
