using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;

namespace Mellow.Script.Tests
{
    public class ArithmeticTests
    {
        [Fact]
        public void ParsesSum()
        {
            string source = "  12   +  34 +56+78    + 9 ";
            ISum sum = Parser.Parse<ISum>(source);
            IValue result = sum.Resolve(new Context());
            Assert.True(result is IntegerValue);
            Assert.Equal(189, ((IntegerValue)result).Value);
        }
    }
}
