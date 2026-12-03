using Mellow.EcmaScript;
using Mellow.EcmaScript.Initialisers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Values;

namespace Mellow.Compilers.Cli
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Parser<Block> parser = new Parser<Block>();

            string source = "{a=1;b=2;c=3;}";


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
