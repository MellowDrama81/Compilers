using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Precedence level: calls, member access and indexing. Each level derives from the next looser one.</summary>
    public interface IPostfix : IUpdate
    {
    }
}
