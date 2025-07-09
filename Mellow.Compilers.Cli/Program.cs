using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;

namespace Mellow.Compilers.Cli
{
    internal class Program
    {
        static void Main(string[] args)
        {
            Parser<Sum> parser = new Parser<Sum>();

            //parser.Write(new Token("NUMBER", 0, "1"));
            //parser.Write(new Token("+", 0, "+"));
            //parser.Write(new Token("NUMBER", 0, "2"));

            Sum sum = parser.Read();

            Console.WriteLine(sum.ToString());

            IValue result = sum.Resolve(new NumberValue(1));

            Console.WriteLine(result);

            return;
        }
    }
}
