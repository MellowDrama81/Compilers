using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Helpers shared by the table-driven script tests: run source and describe the result as text, so each case is a
    /// (source, expected) pair. An exception becomes "ERROR " followed by its message, except that a syntax error is
    /// just "ERROR Not complete", whatever its position (positions are tested in ParseErrorTests).
    /// </summary>
    internal static class ScriptRunner
    {
        public static string Show(IValue? value) => value switch
        {
            null => "none",
            BooleanValue boolean => boolean.Value ? "true" : "false",
            _ => value.ToString() ?? "?",
        };

        /// <summary>Parses and evaluates an expression.</summary>
        public static string Evaluate(string source)
        {
            try { return Show(Parser.Parse<IExpression>(source).Resolve(new Context())); }
            catch (ParseException) { return "ERROR Not complete"; }
            catch (Exception exception) { return "ERROR " + exception.Message; }
        }

        /// <summary>Parses and runs a program, giving what it returns ("none" if it doesn't).</summary>
        public static string Run(string source)
        {
            try
            {
                Context context = new Context();
                Parser.Parse<Block>(source).Run(context);
                return Show(context.Return);
            }
            catch (ParseException) { return "ERROR Not complete"; }
            catch (Exception exception) { return "ERROR " + exception.Message; }
        }

        /// <summary>A table of cases as xUnit member data.</summary>
        public static IEnumerable<object[]> Cases((string Source, string Expected)[] cases) =>
            cases.Select(test => new object[] { test.Source, test.Expected });
    }
}
