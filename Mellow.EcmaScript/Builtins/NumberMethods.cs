using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;
using System.Globalization;
using System.Text;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>Built-in methods available on every integer and number: <c>(2.5).toFixed(2)</c>, <c>255.toString(16)</c>.</summary>
    public static partial class NumberMethods
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            Method("toFixed", (number, args) =>
            {
                if (Realm.Current.IsStandards) return StandardFixed(number.AsDouble(), Arguments.Get(args, 0));
                int digits = Arguments.Integer(args, 0, 0);
                if (digits < 0 || digits > 100) throw new Exception("toFixed digits must be between 0 and 100");
                string format = "F" + digits.ToString(CultureInfo.InvariantCulture);
                return new StringValue(number is IntegerValue integer
                    ? integer.Value.ToString(format, CultureInfo.InvariantCulture)
                    // -0 is written as 0, as in JavaScript (adding 0 turns -0 into 0).
                    : (number.AsDouble() + 0.0).ToString(format, CultureInfo.InvariantCulture));
            }),
            Method("toString", (number, args) =>
            {
                if (Realm.Current.IsStandards) return StandardRadix(number.AsDouble(), Arguments.Get(args, 0));
                int radix = Arguments.Integer(args, 0, 10);
                if (radix < 2 || radix > 36) throw new Exception("toString radix must be between 2 and 36");
                if (radix == 10) return new StringValue(number.AsString());

                double value = number.AsDouble();
                if (number is not IntegerValue && (value != Math.Floor(value) || double.IsInfinity(value)))
                    throw new Exception("toString with a radix needs a whole number");
                return new StringValue(ToRadix(number.AsLong(), radix));
            }),
        }.Concat(AddedMethods()).ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        private static NativeFunction Method(string name, Func<IValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(PrimitiveObject.Unwrap(thisValue) is IValue number and (IntegerValue or NumberValue)
                    ? number : throw new ScriptException(new ErrorValue("TypeError", $"{name} requires a number")), args))
            { Arity = name is "valueOf" or "toLocaleString" ? 0 : 1 };

        private static string ToRadix(long value, int radix)
        {
            if (value == 0) return "0";

            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            bool negative = value < 0;
            // Work with a negative magnitude so long.MinValue doesn't overflow.
            long remaining = negative ? value : -value;
            StringBuilder result = new StringBuilder();
            while (remaining != 0)
            {
                result.Insert(0, digits[(int)-(remaining % radix)]);
                remaining /= radix;
            }
            if (negative) result.Insert(0, '-');
            return result.ToString();
        }
    }
}
