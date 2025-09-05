using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Mellow.Script.Utility;
using Mellow.Script.Values;

namespace Mellow.Script.External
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
                AcceptsType == typeof(sbyte);
                        
            AcceptsNumber = AcceptsInteger ||
                AcceptsType == typeof(double) ||
                AcceptsType == typeof(float);

            AcceptsCharacter = AcceptsType == typeof(char);
            AcceptsString = AcceptsType == typeof(string);

        }

        public ParameterInfo ParameterInfo { get; }

        public Type AcceptsType { get; }
        public bool AcceptsNull { get; }
        public bool AcceptsBoolean { get; }
        public bool AcceptsInteger { get; }
        public bool AcceptsNumber { get; }
        public bool AcceptsCharacter { get; }
        public bool AcceptsString { get; }

        public bool Accepts(IValue value)
        {
            switch(value)
            {
                case NullValue: return AcceptsNull;
                case BooleanValue: return AcceptsBoolean;
                case IntegerValue: return AcceptsInteger;
                case NumberValue: return AcceptsNumber;
                case CharacterValue: return AcceptsCharacter;
                case StringValue: return AcceptsString;
                case ObjectWrapper: return AcceptsType.IsAssignableFrom(value.GetType());
                default: return false;
            }
        }
    }
}
