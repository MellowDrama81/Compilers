using System.Globalization;
using System.Numerics;
using Mellow.Compilers;
using Mellow.EcmaScript.Constants;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>BigInt(value)</c>: a BigInt from a whole number, text (<c>"123"</c>, <c>"0xff"</c>) or a boolean. A fraction,
    /// NaN or text that isn't a whole number is an error, as in JavaScript. It can't be used with <c>new</c>.
    /// <c>BigInt.asIntN(bits, n)</c> and <c>BigInt.asUintN(bits, n)</c> wrap a BigInt to that many bits.
    /// </summary>
    internal sealed class BigIntConstructor : NativeFunction, IConstructor
    {
        public static BigIntConstructor Instance { get; } = new BigIntConstructor();

        private BigIntConstructor() : base("BigInt", (thisValue, args) => new BigIntValue(Convert(Arguments.Get(args, 0))), Members())
        {
            InstanceTest = value => false;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget) =>
            throw new ScriptException(new ErrorValue("TypeError", "BigInt is not a constructor"));

        private static IEnumerable<KeyValuePair<string, IValue>> Members() => new[]
        {
            new KeyValuePair<string, IValue>("asIntN", new NativeFunction("asIntN", (thisValue, args) =>
            {
                (int bits, BigInteger value) = Wrapping(args, "asIntN");
                BigInteger modulus = BigInteger.One << bits;
                BigInteger wrapped = ((value % modulus) + modulus) % modulus;
                return new BigIntValue(bits > 0 && wrapped >= modulus >> 1 ? wrapped - modulus : wrapped);
            })),
            new KeyValuePair<string, IValue>("asUintN", new NativeFunction("asUintN", (thisValue, args) =>
            {
                (int bits, BigInteger value) = Wrapping(args, "asUintN");
                BigInteger modulus = BigInteger.One << bits;
                return new BigIntValue(((value % modulus) + modulus) % modulus);
            })),
        };

        private static (int Bits, BigInteger Value) Wrapping(IReadOnlyList<IValue> args, string method)
        {
            long bits = Arguments.Get(args, 0).AsLong();
            if (bits < 0 || bits > 1 << 20) throw new ScriptException(new ErrorValue("RangeError", $"Invalid number of bits for BigInt.{method}"));
            if (Arguments.Get(args, 1) is not BigIntValue big)
                throw new ScriptException(new ErrorValue("TypeError", $"BigInt.{method} expects a BigInt"));
            return ((int)bits, big.Value);
        }

        internal static BigInteger Convert(IValue value)
        {
            switch (value)
            {
                case BigIntValue big:
                    return big.Value;
                case IntegerValue integer:
                    return integer.Value;
                case NumberValue number:
                    if (!double.IsFinite(number.Value) || number.Value != Math.Floor(number.Value))
                        throw new ScriptException(new ErrorValue("RangeError", $"The number {number} cannot be converted to a BigInt because it is not an integer"));
                    return new BigInteger(number.Value);
                case BooleanValue boolean:
                    return boolean.Value ? BigInteger.One : BigInteger.Zero;
                case StringValue text:
                    return Parse(text.Value) ?? throw new ScriptException(new ErrorValue("SyntaxError", $"Cannot convert {text.Value} to a BigInt"));
                default:
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot convert {ValueFormatter.FormatNested(value)} to a BigInt"));
            }
        }

        /// <summary>Text as a BigInt, as JavaScript's StringToBigInt reads it, or null if it isn't one.</summary>
        internal static BigInteger? Parse(string text)
        {
            text = text.Trim();
            if (text.Length == 0) return BigInteger.Zero;
            if (text.Length > 2 && text[0] == '0' && "xXoObB".IndexOf(text[1]) >= 0)
            {
                int radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
                BigInteger result = 0;
                foreach (char digit in text[2..])
                {
                    int value = digit is >= '0' and <= '9' ? digit - '0' : char.ToLowerInvariant(digit) is >= 'a' and <= 'z' ? char.ToLowerInvariant(digit) - 'a' + 10 : 99;
                    if (value >= radix) return null;
                    result = result * radix + value;
                }
                return result;
            }
            return BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out BigInteger parsed) ? parsed : null;
        }
    }

    /// <summary>Arithmetic, bitwise operators and comparisons on BigInts, used by <see cref="Operations"/>.</summary>
    internal static class BigIntOperations
    {
        /// <summary>
        /// Applies a binary operator if either side is a BigInt: both must be, or it's a <c>TypeError</c>. Gives null if
        /// neither is, for the ordinary number operators to handle.
        /// </summary>
        public static IValue? Binary(IValue left, IValue right, Func<BigInteger, BigInteger, BigInteger> operation)
        {
            if (left is not BigIntValue && right is not BigIntValue) return null;
            if (left is BigIntValue a && right is BigIntValue b) return new BigIntValue(operation(a.Value, b.Value));
            throw new ScriptException(new ErrorValue("TypeError", "Cannot mix BigInt and other types, use explicit conversions"));
        }

        public static BigInteger Divide(BigInteger a, BigInteger b) =>
            b.IsZero ? throw new ScriptException(new ErrorValue("RangeError", "Division by zero")) : BigInteger.Divide(a, b);

        public static BigInteger Remainder(BigInteger a, BigInteger b) =>
            b.IsZero ? throw new ScriptException(new ErrorValue("RangeError", "Division by zero")) : BigInteger.Remainder(a, b);

        public static BigInteger Power(BigInteger a, BigInteger b)
        {
            if (b.Sign < 0) throw new ScriptException(new ErrorValue("RangeError", "Exponent must be non-negative"));
            if (b > int.MaxValue) throw new ScriptException(new ErrorValue("RangeError", "Maximum BigInt size exceeded"));
            return BigInteger.Pow(a, (int)b);
        }

        public static BigInteger Shift(BigInteger a, BigInteger b, bool left)
        {
            if (BigInteger.Abs(b) > 1 << 24) throw new ScriptException(new ErrorValue("RangeError", "Maximum BigInt size exceeded"));
            int count = (int)b;
            return left == count >= 0 ? a << Math.Abs(count) : a >> Math.Abs(count);
        }

        /// <summary>
        /// Compares a BigInt with another value for <c>&lt;</c> and the like, mathematically: <c>1n &lt; 1.5</c> is true.
        /// Gives null when there's no BigInt, or the other side is NaN (so every comparison is false).
        /// </summary>
        public static int? Compare(IValue left, IValue right)
        {
            if (left is not BigIntValue && right is not BigIntValue) return null;
            double? a = Numeric(left), b = Numeric(right);
            if (left is BigIntValue x && right is BigIntValue y) return x.Value.CompareTo(y.Value);
            if (left is BigIntValue big && Exact(right) is BigInteger exactRight) return big.Value.CompareTo(exactRight);
            if (right is BigIntValue other && Exact(left) is BigInteger exactLeft) return exactLeft.CompareTo(other.Value);
            if (a is null || b is null || double.IsNaN(a.Value) || double.IsNaN(b.Value)) return null;
            return a.Value.CompareTo(b.Value);
        }

        /// <summary><c>==</c> between a BigInt and something else: equal if they're the same whole number.</summary>
        public static bool LooselyEquals(BigIntValue big, IValue other) => other switch
        {
            BigIntValue second => big.Value == second.Value,
            BooleanValue boolean => big.Value == (boolean.Value ? 1 : 0),
            StringValue text => BigIntConstructor.Parse(text.Value) is BigInteger parsed && parsed == big.Value,
            IntegerValue or NumberValue => Exact(other) is BigInteger exact && exact == big.Value,
            _ => false,
        };

        /// <summary>A number or text as an exact whole number, or null if it isn't one.</summary>
        private static BigInteger? Exact(IValue value) => value switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number when double.IsFinite(number.Value) && number.Value == Math.Floor(number.Value) => new BigInteger(number.Value),
            StringValue text => BigIntConstructor.Parse(text.Value),
            _ => null,
        };

        private static double? Numeric(IValue value) => value switch
        {
            BigIntValue big => (double)big.Value,
            IntegerValue integer => integer.Value,
            NumberValue number => number.Value,
            StringValue text => Operations.StringToNumber(text.Value),
            BooleanValue boolean => boolean.Value ? 1 : 0,
            NullValue => 0,
            _ => double.NaN,
        };
    }

    /// <summary>A BigInt literal: <c>123n</c>, <c>1_000n</c>.</summary>
    public class BigIntConstant : IConstant
    {
        [Nonterminal]
        public BigIntConstant(Token<Patterns.BigInt> source)
        {
            Source = source;
            Value = new BigIntValue(BigInteger.Parse(source.Value[..^1].Replace("_", ""), CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        public BigIntValue Value { get; }

        public IValue Resolve(Context context) => Value;

        public override string ToString() => Source.Value;
    }
}
