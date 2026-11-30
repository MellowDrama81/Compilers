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
            value = ToNumeric(value);

            if(value is IntegerValue integerValue)
                return new IntegerValue(-integerValue.Value);

            if(value is NumberValue numberValue)
                return new NumberValue(-numberValue.Value);

            throw new Exception();
        }

        public static IValue Positive(IValue value)
        {
            return value;
        }

        public static IValue BitwiseNot(IValue value)
        {
            if (value is IntegerValue integerValue)
                return new IntegerValue(~integerValue.Value);

            throw new Exception();
        }

        public static IValue LogicalNot(IValue value)
        {
            return BooleanValue.From(!value.AsBool());
        }

        public static IValue Add(IValue left, IValue right)
        {
            if (left is StringValue || right is StringValue || left is CharacterValue || right is CharacterValue || left is DateValue || right is DateValue)
                return new StringValue(left.AsString() + right.AsString());

            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() + right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() + right.AsLong());

            throw new Exception();
        }

        public static IValue Subtract(IValue left, IValue right)
        {
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() - right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() - right.AsLong());

            throw new Exception();
        }


        public static IValue Multiply(IValue left, IValue right)
        {
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() * right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() * right.AsLong());

            throw new Exception();
        }

        public static IValue Divide(IValue left, IValue right)
        {
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() / right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() / right.AsLong());

            throw new Exception();
        }

        public static IValue Modulo(IValue left, IValue right)
        {
            left = ToNumeric(left);
            right = ToNumeric(right);

            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value % integerRight.Value);

            throw new Exception();
        }

        public static IValue BitwiseAnd(IValue left, IValue right)
        {
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value & integerRight.Value);

            throw new Exception();
        }

        public static IValue BitwiseOr(IValue left, IValue right)
        {
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value | integerRight.Value);

            throw new Exception();
        }

        public static IValue BitwiseXor(IValue left, IValue right)
        {
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value ^ integerRight.Value);

            throw new Exception();
        }

        public static IValue ShiftLeft(IValue left, IValue right)
        {
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value << (int)integerRight.Value);

            throw new Exception();
        }

        public static IValue ShiftRight(IValue left, IValue right)
        {
            if (left is IntegerValue integerLeft && right is IntegerValue integerRight)
                return new IntegerValue(integerLeft.Value >> (int)integerRight.Value);

            throw new Exception();
        }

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

            if(value is StringValue stringValue)
                return Int64.Parse(stringValue.Value);

            throw new Exception();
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

            if (value is StringValue stringValue)
                return Double.Parse(stringValue.Value);

            throw new Exception();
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
                return integerValue.Value.ToString();

            if (value is NumberValue numberValue)
                return numberValue.Value.ToString();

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

            throw new Exception();
        }
    }
}
