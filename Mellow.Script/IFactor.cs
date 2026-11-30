using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>Precedence level: literals, variables, brackets and function expressions. Each level derives from the next looser one.</summary>
    public interface IFactor : IPostfix
    {
    }
}
