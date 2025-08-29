using Mellow.Script;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;

namespace Mellow.Compilers.Cli
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Parser<IBlock> parser = new Parser<IBlock>();

            string source = "{myVar=1;var a=2;}";


            foreach (char c in source)
            {
                parser.Write(c);
            }

            IBlock block = parser.Read();

            Console.WriteLine(block.ToString());

            Context context = new Context();
            context.Add("myVar", UndefinedValue.Instance);

            block.Run(context);

            Console.WriteLine(context["myVar"]);

            return;
        }
    }
}
