using Mellow.Compilers;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// A function call: <c>f(a, b)</c>. Calling a property (<c>obj.method(x)</c> or <c>obj["method"](x)</c>) passes
    /// <c>obj</c> as <c>this</c>. An optional call, <c>f?.(a)</c>, gives <c>undefined</c> (skipping the rest of the
    /// chain, and without evaluating the arguments) when <c>f</c> is null or undefined. An argument can be a spread,
    /// <c>f(...list)</c>, which passes the list's items as separate arguments.
    /// </summary>
    public class Call : IPostfix, IChainLink
    {
        [Nonterminal]
        public Call(IPostfix target, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Element> arguments, [Literal(")")] Token rightBracket)
            : this(target, null, leftBracket, arguments, rightBracket) { }

        [Nonterminal]
        public Call(IPostfix target, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket)
            : this(target, null, leftBracket, Array.Empty<Element>(), rightBracket) { }

        [Nonterminal]
        public Call(IPostfix target, [Literal("?.")] Token? optional, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Element> arguments, [Literal(")")] Token rightBracket)
        {
            Target = target;
            Optional = optional;
            LeftBracket = leftBracket;
            Arguments = arguments.ToArray();
            RightBracket = rightBracket;
        }

        [Nonterminal]
        public Call(IPostfix target, [Literal("?.")] Token optional, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket)
            : this(target, optional, leftBracket, Array.Empty<Element>(), rightBracket) { }

        public IPostfix Target { get; }
        /// <summary>The <c>?.</c> of an optional call, or <c>null</c>.</summary>
        public Token? Optional { get; }
        public Token LeftBracket { get; }
        public IReadOnlyList<Element> Arguments { get; }
        public Token RightBracket { get; }

        public IValue Resolve(Context context) => Chain.End(ResolveLink(context));

        IValue? IChainLink.ResolveLink(Context context) => ResolveLink(context);

        private IValue? ResolveLink(Context context)
        {
            IValue thisValue = UndefinedValue.Instance;
            IValue? function = Target is IReference reference
                ? reference.ResolveReference(context, out thisValue)
                : Chain.Resolve(Target, context);

            if (function is null) return null;
            if (Optional is not null && Operations.IsNullish(function)) return null;

            if (function is not IFunction callable)
                throw new Exception($"{Target} is not a function");

            IValue[] arguments = Element.ResolveAll(Arguments, context);
            CallStack.Enter(callable, LeftBracket);
            return CallStack.Exit(callable.Call(thisValue, arguments));
        }

        public override string ToString() => $"{Target}{(Optional is null ? "" : "?.")}({string.Join(", ", Arguments)})";
    }
}
