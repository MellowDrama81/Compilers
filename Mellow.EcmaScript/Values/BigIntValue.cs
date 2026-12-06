using System.Globalization;
using System.Numerics;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A BigInt: a whole number of any size, written <c>123n</c> or made by <c>BigInt(value)</c>. Arithmetic between
    /// BigInts is exact, and division truncates. As in JavaScript, mixing a BigInt with an ordinary number in arithmetic
    /// is a <c>TypeError</c>, though they can be compared (<c>1n &lt; 2</c>, <c>1n == 1</c>).
    /// </summary>
    public sealed class BigIntValue : IValue
    {
        private static readonly NativeFunction toStringMethod = new NativeFunction("toString", (thisValue, args) =>
        {
            BigInteger value = Of(thisValue, "toString");
            double radix = Realm.Current.IsStandards && !Arguments.IsMissing(args, 0)
                ? Operations.ToIntegerOrInfinity(Arguments.Get(args, 0)) : Arguments.Integer(args, 0, 10);
            if (radix < 2 || radix > 36) throw new ScriptException(new ErrorValue("RangeError", "toString() radix must be between 2 and 36"));
            return new StringValue(ToText(value, (int)radix));
        });

        private static readonly NativeFunction valueOfMethod = new NativeFunction("valueOf", (thisValue, args) => new BigIntValue(Of(thisValue, "valueOf")));

        internal static void InitializePrototype(Realm realm)
        {
            ObjectValue prototype = realm.BigIntPrototype;
            prototype.DefineOwn(new StringValue("constructor"), Builtins.BigIntConstructor.Instance, enumerable: false);
            prototype.DefineOwn(new StringValue("toString"), toStringMethod.InRealm(realm), enumerable: false);
            prototype.DefineOwn(new StringValue("toLocaleString"), new NativeFunction("toLocaleString", (receiver, args) =>
                Builtins.StandardsIntl.NumberToLocaleString(new BigIntValue(Of(receiver, "toLocaleString")),
                    Arguments.Get(args, 0), Arguments.Get(args, 1))).InRealm(realm), enumerable: false);
            prototype.DefineOwn(new StringValue("valueOf"), valueOfMethod.InRealm(realm), enumerable: false);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("BigInt"), false, false, true);
        }

        public BigIntValue(BigInteger value)
        {
            Value = value;
        }

        public BigInteger Value { get; }

        public IValue this[IValue key]
        {
            get => Realm.Current.IsStandards ? Realm.Current.BigIntPrototype.Get(key, this) : key is StringValue name ? name.Value switch
            {
                "toString" or "toLocaleString" => toStringMethod,
                "valueOf" => valueOfMethod,
                _ => UndefinedValue.Instance,
            } : UndefinedValue.Instance;
            set { }
        }

        public bool Equals(IValue? other) => other is BigIntValue big && big.Value == Value;

        public override bool Equals(object? obj) => obj is IValue value && Equals(value);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The digits, as <c>String(1n)</c> and <c>"" + 1n</c> give them.</summary>
        public string Digits => Value.ToString(CultureInfo.InvariantCulture);

        /// <summary><c>123n</c>, as Node prints a BigInt.</summary>
        public override string ToString() => Digits + "n";

        private static BigInteger Of(IValue value, string method) =>
            PrimitiveObject.Unwrap(value) is BigIntValue big ? big.Value : throw new ScriptException(new ErrorValue("TypeError", $"{method} called on something that isn't a BigInt"));

        internal static string ToText(BigInteger value, int radix)
        {
            if (radix == 10) return value.ToString(CultureInfo.InvariantCulture);
            if (value.IsZero) return "0";
            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            BigInteger remaining = BigInteger.Abs(value);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            while (!remaining.IsZero)
            {
                text.Insert(0, digits[(int)(remaining % radix)]);
                remaining /= radix;
            }
            if (value.Sign < 0) text.Insert(0, '-');
            return text.ToString();
        }
    }
}
