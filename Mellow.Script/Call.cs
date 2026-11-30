using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// A function call: <c>f(a, b)</c>. Calling a member (<c>obj.method(x)</c>) passes <c>obj</c> as <c>this</c>.
    /// </summary>
    public class Call : IPostfix
    {
        [Nonterminal]
        public Call(IPostfix target, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<IResolvable> arguments, [Literal(")")] Token rightBracket)
        {
            Target = target;
            LeftBracket = leftBracket;
            Arguments = arguments.ToArray();
            RightBracket = rightBracket;
        }

        [Nonterminal]
        public Call(IPostfix target, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket)
        {
            Target = target;
            LeftBracket = leftBracket;
            Arguments = Array.Empty<IResolvable>();
            RightBracket = rightBracket;
        }

        public IPostfix Target { get; }
        public Token LeftBracket { get; }
        public IReadOnlyList<IResolvable> Arguments { get; }
        public Token RightBracket { get; }

        public IValue Resolve(Context context)
        {
            IValue thisValue = UndefinedValue.Instance;
            IValue function;

            if (Target is MemberAccess member)
            {
                thisValue = member.Target.Resolve(context);
                function = thisValue[member.Key];
            }
            else
            {
                function = Target.Resolve(context);
            }

            if (function is not IFunction callable)
                throw new Exception($"{Target} is not a function");

            IValue[] arguments = Arguments.Select(argument => argument.Resolve(context)).ToArray();
            return callable.Call(thisValue, arguments);
        }

        public override string ToString() => $"{Target}({string.Join(", ", Arguments)})";
    }
}
