using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators.Arithmetic
{
    /// <summary>Precedence level: ++ and --, prefix and postfix. Each level derives from the next looser one.</summary>
    public interface IUpdate : IUnary
    {
    }
}