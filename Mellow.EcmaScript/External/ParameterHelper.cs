using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Mellow.EcmaScript.Utility;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.External
{
    public class ParameterHelper
    {
        public ParameterHelper(ParameterInfo parameterInfo)
        {
            ParameterInfo = parameterInfo;
            AcceptsType = parameterInfo.ParameterType.NotNullable();
            AcceptsNull = parameterInfo.AcceptsNull();
            AcceptsBoolean = AcceptsType.IsAssignableFrom(typeof(bool));

            AcceptsInteger =
                AcceptsType == typeof(long) ||
                AcceptsType == typeof(int) ||
                AcceptsType == typeof(uint) ||
                AcceptsType == typeof(short) ||
                AcceptsType == typeof(ushort) ||
                AcceptsType == typeof(byte) ||
                AcceptsType == typeof(sbyte) ||
                AcceptsType == typeof(object);

            AcceptsNumber =
                AcceptsType == typeof(double) ||
                AcceptsType == typeof(float) ||
                AcceptsType == typeof(object);

            AcceptsCharacter = AcceptsType.IsAssignableFrom(typeof(char));
            AcceptsString = AcceptsType.IsAssignableFrom(typeof(string));
            AcceptsDate = AcceptsType == typeof(DateTime) || AcceptsType == typeof(DateTimeOffset) || AcceptsType == typeof(object);
        }

        public ParameterInfo ParameterInfo { get; }

        public Type AcceptsType { get; }
        public bool AcceptsNull { get; }
        public bool AcceptsBoolean { get; }
        /// <summary>Accepts an <see cref="IntegerValue"/> (integral types, or object).</summary>
        public bool AcceptsInteger { get; }
        /// <summary>Accepts a <see cref="NumberValue"/> (floating point types, or object).</summary>
        public bool AcceptsNumber { get; }
        public bool AcceptsCharacter { get; }
        public bool AcceptsString { get; }
        /// <summary>Accepts a script date (as a UTC <see cref="DateTime"/> or a <see cref="DateTimeOffset"/>).</summary>
        public bool AcceptsDate { get; }

        public bool IsIntegral => AcceptsInteger && AcceptsType != typeof(object);
        public bool IsFloatingPoint => AcceptsNumber && AcceptsType != typeof(object);

        public object? DefaultValue =>
            ParameterInfo.HasDefaultValue ? ParameterInfo.DefaultValue : Type.Missing;

        public bool Accepts(IValue value)
        {
            switch (value)
            {
                case NullValue: return AcceptsNull;
                case BooleanValue: return AcceptsBoolean;
                // Integers may also be widened to floating point parameters.
                case IntegerValue: return AcceptsInteger || AcceptsNumber;
                case NumberValue: return AcceptsNumber;
                case CharacterValue: return AcceptsCharacter;
                case StringValue: return AcceptsString;
                case DateValue date: return AcceptsDate && date.IsValid;
                case ObjectWrapper wrapper: return AcceptsType.IsInstanceOfType(wrapper.Instance);
                default: return false;
            }
        }

        /// <summary>
        /// Converts a script value to an object suitable for passing to this parameter.
        /// Assumes <see cref="Accepts"/> returned true.
        /// </summary>
        public object? Convert(IValue value)
        {
            switch (value)
            {
                case NullValue: return null;
                case IntegerValue integer when AcceptsType != typeof(object):
                    return System.Convert.ChangeType(integer.Value, AcceptsType);
                case NumberValue number when AcceptsType != typeof(object):
                    return System.Convert.ChangeType(number.Value, AcceptsType);
                case DateValue date when AcceptsType == typeof(DateTimeOffset):
                    return DateTimeOffset.FromUnixTimeMilliseconds((long)date.Time);
                default: return ValueWrapper.Unwrap(value);
            }
        }

        /// <summary>
        /// Compares how specifically this parameter and <paramref name="other"/> match <paramref name="argument"/>.
        /// Positive if this parameter is the better match, negative if <paramref name="other"/> is, zero if neither.
        /// </summary>
        public int CompareSpecificity(ParameterHelper other, IValue argument)
        {
            if (AcceptsType == other.AcceptsType)
            {
                // Prefer T over T? when the argument isn't null.
                bool thisNullable = ParameterInfo.ParameterType != AcceptsType;
                bool otherNullable = other.ParameterInfo.ParameterType != other.AcceptsType;
                return argument is NullValue ? 0 : otherNullable.CompareTo(thisNullable);
            }

            if (argument is IntegerValue or NumberValue)
            {
                int rank = NumericRank(argument).CompareTo(other.NumericRank(argument));
                if (rank != 0) return rank;
            }

            return new InheritenceComparer().Compare(AcceptsType, other.AcceptsType);
        }

        /// <summary>
        /// How well this parameter suits a numeric argument. The script's native types (long, double)
        /// beat narrower ones, and integers prefer integral parameters over floating point ones.
        /// </summary>
        private int NumericRank(IValue argument)
        {
            if (argument is IntegerValue)
            {
                if (AcceptsType == typeof(long)) return 4;
                if (IsIntegral) return 3;
            }
            if (AcceptsType == typeof(double)) return 2;
            if (AcceptsType == typeof(float)) return 1;
            return 0;
        }
    }
}
