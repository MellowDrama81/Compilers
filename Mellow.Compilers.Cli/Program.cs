using Mellow.Script;
using Mellow.Script.Initialisers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;

namespace Mellow.Compilers.Cli
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Parser<ParameterList<Token<Mellow.Script.Patterns.Identifier>>> parser = new Parser<ParameterList<Token<Mellow.Script.Patterns.Identifier>>>();

            string source = "a,bc,def";


            foreach (char c in source)
            {
                parser.Write(c);
            }

            var block = parser.Read();

            return;

            //Console.WriteLine(block.ToString());

            //Context context = new Context();
            //context.Add("myVar", UndefinedValue.Instance);

            //block.Run(context);

            //Console.WriteLine(context["myVar"]);
            //Console.WriteLine(context.Return);
            //return;
        }
    }
}
