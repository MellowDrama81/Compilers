using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Bitwise
{
    /// <summary>Precedence level: &. Each level derives from the next looser one.</summary>
    public interface IBitwiseIntersection : IBitwiseDifference
    {
    }
}
