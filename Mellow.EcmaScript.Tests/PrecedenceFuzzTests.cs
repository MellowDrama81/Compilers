using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Random expression trees are printed with as few brackets as JavaScript's precedence and associativity allow,
    /// parsed and evaluated, and checked against evaluating the tree directly. A wrong precedence level or
    /// associativity in the grammar would change the result. Seeds are fixed, so any failure is reproducible.
    /// </summary>
    public class PrecedenceFuzzTests
    {
        // Precedence levels, loosest first, as in JavaScript.
        private const int Ternary = 1, Or = 2, And = 3, BitOr = 4, BitXor = 5, BitAnd = 6, Equality = 7, Relational = 8,
            Shift = 9, Additive = 10, Multiplicative = 11, Exponent = 12, Unary = 13, Primary = 14;

        private abstract record Node(int Precedence)
        {
            public abstract string Text { get; }
            public abstract object Evaluate();

            /// <summary>This node's text, bracketed if it binds more loosely than its position requires.</summary>
            public string In(int required) => Precedence < required ? $"({Text})" : Text;
        }

        private record Literal(long Value) : Node(Primary)
        {
            public override string Text => Value.ToString();
            public override object Evaluate() => Value;
        }

        private record BoolLiteral(bool Value) : Node(Primary)
        {
            public override string Text => Value ? "true" : "false";
            public override object Evaluate() => Value;
        }

        private record UnaryNode(string Op, Node Operand) : Node(Unary)
        {
            public override string Text
            {
                get
                {
                    string operand = Operand.In(Unary);
                    // Keep "- -3" from running together: "--3" would be a decrement.
                    return Op + ("-~!".Contains(operand[0]) ? " " : "") + operand;
                }
            }

            public override object Evaluate() => Op switch
            {
                "-" => checked(-(long)Operand.Evaluate()),
                "~" => ~(long)Operand.Evaluate(),
                _ => !(bool)Operand.Evaluate(),
            };
        }

        /// <summary>A left-associative binary operator: the right operand must bind more tightly than the operator.</summary>
        private record BinaryNode(string Op, int Level, Node Left, Node Right) : Node(Level)
        {
            public override string Text => $"{Left.In(Level)} {Op} {Right.In(Level + 1)}";

            public override object Evaluate()
            {
                object left = Left.Evaluate(), right = Right.Evaluate();
                return Op switch
                {
                    "+" => checked((long)left + (long)right),
                    "-" => checked((long)left - (long)right),
                    "*" => checked((long)left * (long)right),
                    "<<" => (long)left << (int)(long)right,
                    ">>" => (long)left >> (int)(long)right,
                    ">>>" => (long)((uint)(long)left >> (int)((long)right & 31)),
                    "&" => (long)left & (long)right,
                    "|" => (long)left | (long)right,
                    "^" => (long)left ^ (long)right,
                    "<" => (long)left < (long)right,
                    ">" => (long)left > (long)right,
                    "<=" => (long)left <= (long)right,
                    ">=" => (long)left >= (long)right,
                    "==" or "===" => left.Equals(right),
                    "!=" or "!==" => !left.Equals(right),
                    "&&" => (bool)left && (bool)right,
                    "||" => (bool)left || (bool)right,
                    _ => throw new InvalidOperationException(Op),
                };
            }
        }

        /// <summary>
        /// <c>**</c>: right-associative, and its left operand can't be a unary expression (<c>-2 ** 2</c> is a syntax
        /// error), so a unary left operand is bracketed.
        /// </summary>
        private record PowerNode(Node Left, Node Right) : Node(Exponent)
        {
            public override string Text => $"{Left.In(Primary)} ** {Right.In(Exponent)}";

            public override object Evaluate()
            {
                long baseValue = (long)Left.Evaluate(), exponent = (long)Right.Evaluate(), result = 1;
                for (long i = 0; i < exponent; i++) result = checked(result * baseValue);
                return result;
            }
        }

        private record TernaryNode(Node Condition, Node IfTrue, Node IfFalse) : Node(Ternary)
        {
            // The condition must bind more tightly than ?:; the branches can be anything (?: is right-associative).
            public override string Text => $"{Condition.In(Or)} ? {IfTrue.In(Ternary)} : {IfFalse.In(Ternary)}";
            public override object Evaluate() => (bool)Condition.Evaluate() ? IfTrue.Evaluate() : IfFalse.Evaluate();
        }

        private sealed class Generator
        {
            private readonly Random random;
            public Generator(int seed) => random = new Random(seed);

            private T Pick<T>(params T[] options) => options[random.Next(options.Length)];

            public Node Integer(int depth)
            {
                if (depth == 0 || random.NextDouble() < 0.2) return new Literal(random.Next(10));
                switch (random.Next(6))
                {
                    case 0: return new UnaryNode(Pick("-", "~"), Integer(depth - 1));
                    case 4:
                        // Exponents stay small literals, so results stay in range; the base can be any expression.
                        return new PowerNode(Integer(depth - 1), new Literal(random.Next(3)));
                    case 1: return new TernaryNode(Boolean(depth - 1), Integer(depth - 1), Integer(depth - 1));
                    case 2:
                        // Shift counts stay small literals, so the oracle and the script agree without overflow.
                        return new BinaryNode(Pick("<<", ">>", ">>>"), Shift, Integer(depth - 1), new Literal(random.Next(5)));
                    default:
                        (string op, int level) = Pick(("+", Additive), ("-", Additive), ("*", Multiplicative), ("&", BitAnd), ("|", BitOr), ("^", BitXor));
                        return new BinaryNode(op, level, Integer(depth - 1), Integer(depth - 1));
                }
            }

            public Node Boolean(int depth)
            {
                if (depth == 0) return random.Next(2) == 0 ? new BoolLiteral(random.Next(2) == 0) : new BinaryNode("<", Relational, new Literal(random.Next(10)), new Literal(random.Next(10)));
                switch (random.Next(6))
                {
                    case 0: return new UnaryNode("!", Boolean(depth - 1));
                    case 1: return new BinaryNode(Pick("<", ">", "<=", ">="), Relational, Integer(depth - 1), Integer(depth - 1));
                    case 2: return new BinaryNode(Pick("==", "!=", "===", "!=="), Equality, Integer(depth - 1), Integer(depth - 1));
                    case 3: return new BinaryNode(Pick("==", "!=", "===", "!=="), Equality, Boolean(depth - 1), Boolean(depth - 1));
                    case 4: return new BinaryNode("&&", And, Boolean(depth - 1), Boolean(depth - 1));
                    default: return new BinaryNode("||", Or, Boolean(depth - 1), Boolean(depth - 1));
                }
            }
        }

        private static object? Expected(Node node)
        {
            try { return node.Evaluate(); }
            catch (OverflowException) { return null; }   // outside what the oracle covers; skipped
        }

        private static object Actual(IValue value) => value switch
        {
            IntegerValue integer => integer.Value,
            // The model has no -0, which -(0) and 0 * -1 give, and a whole number plus -0 is a number, so whole
            // numbers compare as integers.
            NumberValue number when number.Value == Math.Floor(number.Value) && Math.Abs(number.Value) < 1e15 => (long)number.Value,
            BooleanValue boolean => boolean.Value,
            _ => value.ToString() ?? "",
        };

        [Fact]
        public void RandomExpressionsEvaluateAsTheirTrees()
        {
            const int count = 400;
            var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
            int checkedCount = 0;

            Parallel.For(1, count + 1, seed =>
            {
                Generator generator = new Generator(seed);
                Node tree = seed % 2 == 0 ? generator.Integer(4) : generator.Boolean(4);
                object? expected = Expected(tree);
                if (expected is null) return;

                Interlocked.Increment(ref checkedCount);
                string text = tree.Text;
                try
                {
                    object actual = Actual(Interpreter.Evaluate(text));
                    if (!actual.Equals(expected)) failures.Add($"seed {seed}: {text} gave {actual}, expected {expected}");
                }
                catch (Exception exception)
                {
                    failures.Add($"seed {seed}: {text} threw {exception.GetType().Name}: {exception.Message}");
                }
            });

            Assert.True(failures.IsEmpty, string.Join("\n", failures.OrderBy(failure => failure).Take(10)));
            Assert.InRange(checkedCount, count * 9 / 10, count);
        }

        [Fact]
        public void PrintingUsesFewBrackets()
        {
            // A sanity check on the printer: these must come out without the brackets precedence makes unnecessary.
            Node sum = new BinaryNode("+", Additive, new Literal(1), new BinaryNode("*", Multiplicative, new Literal(2), new Literal(3)));
            Assert.Equal("1 + 2 * 3", sum.Text);
            Node leftChain = new BinaryNode("-", Additive, new BinaryNode("-", Additive, new Literal(5), new Literal(2)), new Literal(1));
            Assert.Equal("5 - 2 - 1", leftChain.Text);
            Node rightChain = new BinaryNode("-", Additive, new Literal(5), new BinaryNode("-", Additive, new Literal(2), new Literal(1)));
            Assert.Equal("5 - (2 - 1)", rightChain.Text);
            Node power = new PowerNode(new Literal(2), new PowerNode(new Literal(3), new Literal(2)));
            Assert.Equal("2 ** 3 ** 2", power.Text);
            Node negativeBase = new PowerNode(new UnaryNode("-", new Literal(2)), new Literal(2));
            Assert.Equal("(-2) ** 2", negativeBase.Text);
            Node nestedTernary = new TernaryNode(new BoolLiteral(false), new Literal(1), new TernaryNode(new BoolLiteral(true), new Literal(2), new Literal(3)));
            Assert.Equal("false ? 1 : true ? 2 : 3", nestedTernary.Text);
        }
    }
}
