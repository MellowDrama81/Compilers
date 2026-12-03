using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;

namespace Mellow.EcmaScript.Tests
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
            // program, so the host doesn't see them afterwards: reading one is a ReferenceError.
            Context context = ContextWith(("result", NullValue.Instance));
            Interpreter.Run("{ var local = 5; result = local * 2; }", context);

            Assert.Equal(new IntegerValue(10), context["result"]);
            ScriptException error = Assert.ThrowsAny<ScriptException>(() => context["local"]);
            Assert.Equal("local is not defined", error.Message);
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

        private class Values
        {
            public double Double => 1.5;
            public float Float => 0.5f;
            public bool Bool => true;
            public char Char => 'c';
            public byte Byte => 200;
            public sbyte SByte => -5;
            public short Short => -300;
            public ushort UShort => 60000;
            public uint UInt => 4000000000;
            public int Int => 7;

            // What .NET receives for each script value passed as an object.
            public string Describe(object? value) => value?.GetType().Name ?? "null";

            public override string ToString() => "the values";
        }

        [Fact]
        public void DotNetPrimitivesBecomeScriptValues()
        {
            IValue result = RunWith(
                "{ return [v.Double + 1, v.Float, v.Bool && true, v.Char, v.Byte + v.SByte, v.Short, v.UShort, v.UInt, v.Int * 2]; }",
                "v", new Values());
            Assert.Equal("[2.5, 0.5, true, 'c', 195, -300, 60000, 4000000000, 14]", result.ToString());
        }

        [Fact]
        public void ScriptValuesBecomeDotNetValues()
        {
            IValue result = RunWith(
                "{ return [v.Describe(1), v.Describe(1.5), v.Describe(\"abc\"[0]), v.Describe(true), v.Describe(\"s\"), v.Describe(null), v.Describe(v)]; }",
                "v", new Values());
            // Indexing a string gives a one-character string, as in JavaScript, so it reaches .NET as a string.
            Assert.Equal("[\"Int64\", \"Double\", \"String\", \"Boolean\", \"String\", \"null\", \"Values\"]", result.ToString());
        }

        [Fact]
        public void DotNetObjectsCompareAndIndexLikeObjects()
        {
            // == converts a .NET object to its ToString() when compared with text; indexing by number finds nothing.
            Assert.Equal(BooleanValue.True, RunWith("{ return v == \"the values\"; }", "v", new Values()));
            Assert.Equal(UndefinedValue.Instance, RunWith("{ return v[0]; }", "v", new Values()));
            Exception unsettable = Assert.ThrowsAny<Exception>(() => RunWith("{ v[0] = 1; }", "v", new Values()));
            Assert.Equal("Can't set index 0 on ObjectWrapper", unsettable.Message);
            Exception missing = Assert.ThrowsAny<Exception>(() => RunWith("{ v.Nope = 1; }", "v", new Values()));
            Assert.Equal("'Values' has no property 'Nope'", missing.Message);
        }

        [Fact]
        public void HostsCanBuildValuesAndListTheBuiltIns()
        {
            Context context = ContextWith(("items", new ListValue()));
            Assert.Equal(new IntegerValue(2), Interpreter.Run("{ items.push(1, 2); return items.length; }", context));

            Assert.Contains("Math", Mellow.EcmaScript.Builtins.Globals.Names);
            Assert.Contains("push", Mellow.EcmaScript.Builtins.ArrayMethods.Names);
            Assert.Contains("padStart", Mellow.EcmaScript.Builtins.StringMethods.Names);
            Assert.Contains("toFixed", Mellow.EcmaScript.Builtins.NumberMethods.Names);
            Assert.Contains("exec", Mellow.EcmaScript.Builtins.RegexMethods.Names);
            Assert.Contains("toISOString", Mellow.EcmaScript.Builtins.DateMethods.Names);
        }
    }
}
