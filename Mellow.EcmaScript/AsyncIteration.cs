using System.Runtime.CompilerServices;
using Mellow.Compilers;
using Mellow.EcmaScript.ControlFlow;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// <c>for await (binding of iterable) statement</c>: in an async function, async generator or at the top level of a
    /// program, steps through an async iterable (one with a <c>[Symbol.asyncIterator]</c> method, such as an async
    /// generator), awaiting each <c>next()</c>. An ordinary iterable works too, with each item awaited, so
    /// <c>for await (const x of [p1, p2])</c> gives the promises' values in order. It's run by the resumable
    /// interpreter (see <see cref="Coroutines.Resumable"/>), since it pauses.
    /// </summary>
    public abstract class ForAwaitLoop : ForOfLoop
    {
        protected ForAwaitLoop(ForBinding binding, IResolvable iterable, IBlock body) : base(binding, iterable, body) { }

        /// <summary>Only reached outside an async function, where <c>for await</c> isn't allowed.</summary>
        protected override IEnumerable<IValue> Items(Context context) =>
            throw new ScriptException(new ErrorValue("SyntaxError", "for await is only valid in async functions and at the top level of a program"));
    }

    /// <summary>See <see cref="ForAwaitLoop"/>.</summary>
    public class ForAwaitOf : ForAwaitLoop, IClosedBlock
    {
        [Nonterminal]
        public ForAwaitOf([Keyword("for")] Token keyword, [Keyword("await")] Token await, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("of")] Token of, IResolvable iterable, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(binding, iterable, body) { }
    }

    /// <summary>See <see cref="ForAwaitLoop"/>.</summary>
    public class OpenForAwaitOf : ForAwaitLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenForAwaitOf([Keyword("for")] Token keyword, [Keyword("await")] Token await, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("of")] Token of, IResolvable iterable, [Literal(")")] Token rightBracket, IOpenBlock body)
            : base(binding, iterable, body) { }
    }

    /// <summary>
    /// <c>import(specifier)</c>: loads a module while the program runs, giving a promise for its namespace object, or
    /// rejected if it can't be found or fails. Unlike an <c>import</c> declaration, it can be used anywhere, and the
    /// specifier can be worked out.
    /// </summary>
    public class ImportCall : IFactor
    {
        [Nonterminal]
        public ImportCall([Keyword("import")] Token keyword, [Literal("(")] Token leftBracket, IResolvable specifier, [Literal(")")] Token rightBracket)
        {
            Specifier = specifier;
        }

        public IResolvable Specifier { get; }

        public IValue Resolve(Context context)
        {
            IValue specifier = Specifier.Resolve(context);
            try
            {
                return PromiseValue.From(Modules.Load(Conversions.ToPrimitive(specifier, PrimitiveHint.String).AsString(), context).Namespace);
            }
            catch (Exception exception) when (exception is not StackOverflowException)
            {
                return PromiseValue.Rejected(ScriptException.ToValue(exception));
            }
        }

        public override string ToString() => $"import({Specifier})";
    }

    /// <summary>
    /// <c>import.meta</c>: an object describing the current module. Its <c>url</c> is the module's specifier, or
    /// <c>undefined</c> in the program the host ran. It's the same object each time, and scripts can add to it.
    /// </summary>
    public class ImportMeta : IFactor
    {
        private static readonly ConditionalWeakTable<object, ObjectValue> objects = new ConditionalWeakTable<object, ObjectValue>();

        [Nonterminal]
        public ImportMeta([Keyword("import")] Token keyword, [Literal(".")] Token dot, [Keyword("meta")] Token meta) { }

        public IValue Resolve(Context context)
        {
            ModuleRecord? module = Modules.Current(context);
            return objects.GetValue((object?)module ?? context.Root, _ =>
            {
                ObjectValue meta = new ObjectValue(NullValue.Instance);
                meta[new StringValue("url")] = module is null ? UndefinedValue.Instance : new StringValue(module.Specifier);
                return meta;
            });
        }

        public override string ToString() => "import.meta";
    }
}
