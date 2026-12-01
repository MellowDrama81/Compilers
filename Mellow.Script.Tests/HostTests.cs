using Mellow.Compilers;
using Mellow.Script.External;
using Mellow.Script.Values;
using System.Text;

namespace Mellow.Script.Tests
{
    /// <summary>How a C# host uses the interpreter: parsing once and running many times, sharing variables, and .NET interop edge cases.</summary>
    public class HostTests
    {
        private const string Counter = "{ var total = 0; for (var i = 1; i <= limit; i += 1) total += i; count = count + 1; return total; }";

        private static Context ContextWith(params (string Name, IValue Value)[] variables)
        {
            Context context = new Context();
            foreach ((string name, IValue value) in variables) context.Add(name, value);
            return context;
        }

        [Fact]
        public void AParsedProgramCanRunManyTimes()
        {
            Block program = Interpreter.Parse(Counter);

            Context first = ContextWith(("limit", new IntegerValue(4)), ("count", new IntegerValue(0)));
            program.Run(first);
            Context second = ContextWith(("limit", new IntegerValue(10)), ("count", new IntegerValue(0)));
            program.Run(second);
            program.Run(second);

            Assert.Equal(new IntegerValue(10), first.Return);
            Assert.Equal(new IntegerValue(1), first["count"]);
            Assert.Equal(new IntegerValue(55), second.Return);
            Assert.Equal(new IntegerValue(2), second["count"]);
        }

        [Fact]
        public void AParsedProgramCanRunOnManyThreadsAtOnce()
        {
            // The syntax tree holds no run state, so one parsed program can serve many threads, each with its own context.
            Block program = Interpreter.Parse(Counter);
            Parallel.For(1, 65, limit =>
            {
                Context context = ContextWith(("limit", new IntegerValue(limit)), ("count", new IntegerValue(0)));
                program.Run(context);
                Assert.Equal(new IntegerValue(limit * (limit + 1) / 2), context.Return);
            });
        }

        [Fact]
        public void HostVariablesCanBeReadBackButScriptDeclarationsAreScoped()
        {
            // Variables the host adds are shared with the script. Variables the script declares with var belong to the
            // program's block, so the host doesn't see them afterwards.
            Context context = ContextWith(("result", NullValue.Instance));
            Interpreter.Run("{ var local = 5; result = local * 2; }", context);

            Assert.Equal(new IntegerValue(10), context["result"]);
            Assert.Equal(UndefinedValue.Instance, context["local"]);
        }

        [Fact]
        public void EvaluateUsesTheGivenContext()
        {
            Context context = ContextWith(("x", new IntegerValue(4)));
            Assert.Equal(new IntegerValue(8), Interpreter.Evaluate("x * 2", context));
            Assert.Equal(new IntegerValue(3), Interpreter.Evaluate("Math.max(1, 3)"));
        }

        [Fact]
        public void ReturnIsUndefinedWhenAProgramDoesntReturn()
        {
            Assert.Equal(UndefinedValue.Instance, Interpreter.Run("{ var x = 1; }"));
        }

        private class Calculator
        {
            public long Add(long a, long b) => a + b;
            public long Sum(params long[] values) => values.Sum();
            public string? Nothing() => null;
            public object? NothingObject() => null;
            public string? Missing { get; set; }
        }

        private struct Point
        {
            public long X { get; set; }
            public long Y { get; set; }
        }

        private static IValue RunWith(string source, string name, object host) =>
            Interpreter.Run(source, ContextWith((name, ValueWrapper.Wrap(host))));

        [Fact]
        public void WrongArgumentCountsAreReported()
        {
            Exception tooMany = Assert.ThrowsAny<Exception>(() => RunWith("{ return calc.Add(1, 2, 3); }", "calc", new Calculator()));
            Assert.Contains("No overload of 'Add' accepts 3 argument(s)", tooMany.Message);
            Exception tooFew = Assert.ThrowsAny<Exception>(() => RunWith("{ return calc.Add(1); }", "calc", new Calculator()));
            Assert.Contains("No overload of 'Add' accepts 1 argument(s)", tooFew.Message);
            Assert.Equal(new IntegerValue(3), RunWith("{ return calc.Add(1, 2); }", "calc", new Calculator()));

            // A script can catch it like any other error.
            Assert.Equal(new StringValue("Error"), RunWith("{ try { calc.Add(); } catch (e) { return e.name; } }", "calc", new Calculator()));
        }

        [Fact]
        public void ParamsArraysArentSupported()
        {
            // Documents a limitation: a params parameter takes neither separate arguments nor a list.
            Exception separate = Assert.ThrowsAny<Exception>(() => RunWith("{ return calc.Sum(1, 2, 3); }", "calc", new Calculator()));
            Assert.Contains("No overload of 'Sum'", separate.Message);
            Exception list = Assert.ThrowsAny<Exception>(() => RunWith("{ return calc.Sum([1, 2, 3]); }", "calc", new Calculator()));
            Assert.Contains("No overload of 'Sum'", list.Message);
        }

        [Fact]
        public void NullsFromDotNetBecomeScriptNull()
        {
            Assert.Equal(NullValue.Instance, RunWith("{ return calc.Nothing(); }", "calc", new Calculator()));
            Assert.Equal(NullValue.Instance, RunWith("{ return calc.NothingObject(); }", "calc", new Calculator()));
            Assert.Equal(NullValue.Instance, RunWith("{ return calc.Missing; }", "calc", new Calculator()));
            Assert.Equal(BooleanValue.True, RunWith("{ return calc.Nothing() == null; }", "calc", new Calculator()));
        }

        [Fact]
        public void CallsDotNetMethodsAndProperties()
        {
            StringBuilder builder = new StringBuilder();
            Context context = new Context();
            context.Add("sb", ValueWrapper.Wrap(builder));

            Parser.Parse<Block>("{ sb.Append(\"hi \"); sb.Append(42); sb.Capacity = 64; return sb.Length; }").Run(context);

            Assert.Equal("hi 42", builder.ToString());
            Assert.Equal(64, builder.Capacity);
            Assert.Equal(new IntegerValue(5), context.Return);
        }

        [Fact]
        public void StructsAreCopiedWhenWrapped()
        {
            // A struct is boxed when it's wrapped, so the script works on its own copy: reads see the values, and
            // writes change the script's copy but not the host's original.
            Point original = new Point { X = 1, Y = 2 };
            IValue result = RunWith("{ var before = point.X + point.Y; point.X = 10; return [before, point.X]; }", "point", original);

            Assert.Equal("[3, 10]", result.ToString());
            Assert.Equal(1, original.X);
        }
    }
}
