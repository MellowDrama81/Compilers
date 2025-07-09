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
            if (left is StringValue || right is StringValue)
                return new StringValue(left.AsString() + right.AsString());

            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() + right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() + right.AsLong());

            throw new Exception();
        }

        public static IValue Subtract(IValue left, IValue right)
        {
            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() - right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() - right.AsLong());

            throw new Exception();
        }


        public static IValue Multiply(IValue left, IValue right)
        {
            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() * right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() * right.AsLong());

            throw new Exception();
        }

        public static IValue Divide(IValue left, IValue right)
        {
            if (left is NumberValue || right is NumberValue)
                return new NumberValue(left.AsDouble() / right.AsDouble());

            if (left is IntegerValue || right is IntegerValue)
                return new IntegerValue(left.AsLong() / right.AsLong());

            throw new Exception();
        }

        public static IValue Modulo(IValue left, IValue right)
        {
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

        public static long AsLong(this IValue value)
        {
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
                return integerValue.Value > 0;

            if (value is NumberValue numberValue)
                return numberValue.Value > 0;

            if (value is BooleanValue booleanValue)
                return booleanValue.Value;

            if (value is NullValue || value is UndefinedValue)
                return false;

            if (value is StringValue stringValue)
                return stringValue.Value.Length > 0;

            throw new Exception();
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

            throw new Exception();
        }
    }
}
