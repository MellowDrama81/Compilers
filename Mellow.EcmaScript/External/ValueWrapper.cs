using Mellow.EcmaScript.Constants;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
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
                // Dates become script dates. A DateTime's Kind says how to read it: UTC, or else the host's local time.
                case DateTimeOffset offsetSource: return new DateValue(offsetSource.ToUnixTimeMilliseconds());
                case DateTime dateSource: return new DateValue(dateSource.Kind == DateTimeKind.Utc
                    ? new DateTimeOffset(dateSource).ToUnixTimeMilliseconds()
                    : DateValue.FromLocal((dateSource - DateTime.UnixEpoch).TotalMilliseconds));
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
                case DateValue dateSource: return dateSource.IsValid
                    ? DateTime.UnixEpoch.AddMilliseconds(dateSource.Time)
                    : throw new Exception("An invalid date can't be passed to .NET");
                default: throw new Exception();
            }
        }
    }
}
