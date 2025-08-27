using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;

namespace Mellow.Compilers.Cli
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Parser<ISum> parser = new Parser<ISum>();

            string source = "1    +2   +3-4 + 5* 6     ";
            
            foreach (char c in source)
            {
                parser.Write(c);
            }

            ISum sum = parser.Read();

            Console.WriteLine(sum.ToString());

            IValue result = sum.Resolve(new NumberValue(1));

            Console.WriteLine(result);

            return;
        }
    }
}
