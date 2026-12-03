using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Precedence level: literals, variables, brackets and function expressions. Each level derives from the next looser one.</summary>
    public interface IFactor : IPostfix
    {
    }
}
