using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Comparison
{
    public class NotEqual : BinaryOperation, IEquality
    {
        [Nonterminal]
        public NotEqual(IEquality left, [Literal("!=")] Token op, IRelational right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.NotEqual(left, right);
    }
}
