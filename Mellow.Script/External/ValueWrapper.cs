using Mellow.Script.Constants;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
{
    public static class ValueWrapper
    {
        public static IValue Wrap(this object? source)
        {
            switch (source)
            {
                case null: return NullValue.Instance;
                case bool boolSource: return BooleanValue.From(boolSource);
                case long longSource: return new IntegerValue(longSource);
                case int intSource: return new IntegerValue(intSource);
                case uint uintSource: return new IntegerValue(uintSource);
                case short shortSource: return new IntegerValue(shortSource);
                case ushort ushorSource: return new IntegerValue(ushorSource);
                case byte byteSource: return new IntegerValue(byteSource);
                case sbyte sbyteSource: return new IntegerValue(sbyteSource);
                case double doubleSource: return new NumberValue(doubleSource);
                case float floatSource: return new NumberValue(floatSource);
                case char charSource: return new CharacterValue(charSource);
                case string stringSource: return new StringValue(stringSource);
                default: return new ObjectWrapper(UndefinedValue.Instance, source);
            }
        }

        public static object? Unwrap(this IValue source)
        {
            switch (source)
            {
                case NullValue: return null;
                case BooleanValue boolSource: return boolSource.Value;                        ;
                case IntegerValue longSource: return longSource.Value;
                case NumberValue doubleSource: return doubleSource.Value;
                case CharacterValue charSource: return charSource.Value;
                case StringValue stringSource: return stringSource.Value;
                case ObjectWrapper objectSource: return objectSource.Instance;
                default: throw new Exception();
            }
        }
    }
}
