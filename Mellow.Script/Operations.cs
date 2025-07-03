using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public static class Operations
    {
        public static IValue Add(IValue left, IValue right)
        {
            if(left is NumberValue leftNumber && right is NumberValue rightNumber)
                return new NumberValue(leftNumber.Value + rightNumber.Value);

            throw new Exception();
        }

        public static IValue Subtract(IValue left, IValue right)
        {
            if (left is NumberValue leftNumber && right is NumberValue rightNumber)
                return new NumberValue(leftNumber.Value - rightNumber.Value);

            throw new Exception();
        }

        public static IValue Multiply(IValue left, IValue right)
        {
            if (left is NumberValue leftNumber && right is NumberValue rightNumber)
                return new NumberValue(leftNumber.Value * rightNumber.Value);

            throw new Exception();
        }

        public static IValue Divide(IValue left, IValue right)
        {
            if (left is NumberValue leftNumber && right is NumberValue rightNumber)
                return new NumberValue(leftNumber.Value / rightNumber.Value);

            throw new Exception();
        }
    }
}
