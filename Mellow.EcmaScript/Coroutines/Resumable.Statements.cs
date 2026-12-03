using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.ControlFlow;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Coroutines
{
    /// <summary>
    /// The resumable interpreter: runs the body of a generator or async function (or a program with a top-level
    /// <c>await</c>) so that it can pause at a <c>yield</c> or <c>await</c> and carry on later.
    /// </summary>
    /// <remarks>
    /// <para>The ordinary interpreter is plain recursion (<see cref="IBlock.Run"/>, <see cref="IExpression.Resolve"/>),
    /// which can't stop half-way and come back. Here each statement and expression is a C# iterator instead, which
    /// produces a <see cref="Suspension"/> at each pause and keeps its place until it's continued. A node only takes
    /// this path if it contains a <c>yield</c> or <c>await</c> (see <see cref="Suspendable"/>); everything else in the
    /// body runs on the ordinary interpreter, so generators and async functions only pay for the parts that pause.</para>
    /// <para>Each method here mirrors the <c>Run</c> or <c>Resolve</c> of the node it handles, and must keep the same
    /// semantics. Methods that don't pause run straight away, rather than when the iterator is first stepped, which is
    /// the same thing as long as callers step it at once.</para>
    /// </remarks>
    internal static partial class Resumable
    {
        private static readonly IEnumerable<Suspension> none = Array.Empty<Suspension>();

        /// <summary>
        /// A function's body, which doesn't start until it's first stepped: a generator's body doesn't run until the
        /// first <c>next()</c>.
        /// </summary>
        public static IEnumerable<Suspension> Body(IBlock body, Context scope)
        {
            foreach (Suspension suspension in Run(body, scope)) yield return suspension;
        }

        public static IEnumerable<Suspension> Run(IBlock statement, Context context)
        {
            if (!Suspendable.Contains(statement))
            {
                statement.Run(context);
                return none;
            }

            return statement switch
            {
                Block block => RunBlock(block, context),
                Statement simple => RunStatement(simple, context),
                Conditional conditional => RunIf(conditional, context),
                LabelledStatement labelled => RunLabelled(labelled, context, Array.Empty<string>()),
                ILabelledLoop loop => RunLoop(loop, context, Array.Empty<string>()),
                Switch choice => RunSwitch(choice, context),
                Try attempt => RunTry(attempt, context),
                Initialisers.ArrowFunction.ExpressionBody body => RunExpressionBody(body, context),
                ExportDeclaration { Declaration: VariableDeclaration } export => RunExport(export, context),
                ExportDefault { Value: not null } export => RunExportDefault(export, context),
                _ => throw Unsupported(statement),
            };
        }

        /// <summary><c>export const x = await f();</c>: see <see cref="ExportDeclaration.Run"/>.</summary>
        private static IEnumerable<Suspension> RunExport(ExportDeclaration export, Context context)
        {
            foreach (Suspension suspension in Declare((VariableDeclaration)export.Declaration, context)) yield return suspension;
            export.Register(context);
        }

        /// <summary><c>export default await f();</c>: see <see cref="ExportDefault.Run"/>.</summary>
        private static IEnumerable<Suspension> RunExportDefault(ExportDefault export, Context context)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension suspension in Evaluate(export.Value!, context, value)) yield return suspension;
            IValue exported = value.Value;
            ExportDefault.Register(context, () => exported);
        }

        /// <summary>An arrow function's expression body, whose value is returned.</summary>
        private static IEnumerable<Suspension> RunExpressionBody(Initialisers.ArrowFunction.ExpressionBody body, Context context)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension suspension in Evaluate(body.Expression!, context, value)) yield return suspension;
            context.Return = value.Value;
        }

        /// <summary>See <see cref="Block.Run"/>.</summary>
        private static IEnumerable<Suspension> RunBlock(Block block, Context context)
        {
            Context inner = new Context(context);
            VariableDeclaration.Hoist(inner, block.LexicalNames);
            foreach (IBlock child in block.Children)
            {
                if (child is IHoistedStatement { IsHoisted: true } hoisted) hoisted.Hoist(inner);
            }

            foreach (IBlock child in block.Children)
            {
                if (child is IHoistedStatement { IsHoisted: true }) continue;
                foreach (Suspension suspension in Run(child, inner)) yield return suspension;
                if (inner.Interrupted)
                {
                    if (context.Parent is null && inner.Jump != Jump.None)
                        throw new Exception(inner.UnhandledJumpMessage());

                    context.TakeInterruption(inner);
                    yield break;
                }
            }
        }

        /// <summary>See <see cref="Statement.Run"/> and the <see cref="IExecutable"/>s.</summary>
        private static IEnumerable<Suspension> RunStatement(Statement statement, Context context)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            switch (statement.Body)
            {
                case IExpression expression:
                    foreach (Suspension suspension in Evaluate(expression, context, value)) yield return suspension;
                    break;

                case VariableDeclaration declaration:
                    foreach (Suspension suspension in Declare(declaration, context)) yield return suspension;
                    break;

                case Return result:
                    if (result.Source is not null)
                        foreach (Suspension suspension in Evaluate(result.Source, context, value)) yield return suspension;
                    context.Return = value.Value;
                    break;

                case Throw error:
                    foreach (Suspension suspension in Evaluate(error.Value, context, value)) yield return suspension;
                    throw new ScriptException(value.Value);

                default:
                    throw Unsupported(statement.Body);
            }
        }

        /// <summary>See <see cref="VariableDeclaration.Execute"/> and <see cref="VariableDeclarator.Declare"/>.</summary>
        private static IEnumerable<Suspension> Declare(VariableDeclaration declaration, Context context)
        {
            foreach (VariableDeclarator declarator in declaration.Declarators)
            {
                if (declarator.Value is null || !Suspendable.Contains(declarator.Value))
                {
                    declarator.Declare(context, declaration.Kind);
                    continue;
                }

                Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
                foreach (Suspension suspension in Evaluate(declarator.Value, context, value)) yield return suspension;
                declarator.Bind(context, declaration.Kind, value.Value);
            }
        }

        /// <summary>See <see cref="Conditional.Run"/>.</summary>
        private static IEnumerable<Suspension> RunIf(Conditional conditional, Context context)
        {
            Slot<IValue> condition = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension suspension in Evaluate(conditional.Condition, context, condition)) yield return suspension;

            IBlock? branch = condition.Value.AsBool() ? conditional.Then : conditional.Otherwise;
            if (branch is null) yield break;
            foreach (Suspension suspension in Run(branch, context)) yield return suspension;
        }

        /// <summary>See <see cref="LabelledStatement.Run"/>.</summary>
        private static IEnumerable<Suspension> RunLabelled(LabelledStatement statement, Context context, IReadOnlyCollection<string> outerLabels)
        {
            string[] labels = outerLabels.Append(statement.Label).ToArray();

            IEnumerable<Suspension> body = statement.Body switch
            {
                LabelledStatement inner => RunLabelled(inner, context, labels),
                ILabelledLoop loop when Suspendable.Contains(statement.Body) => RunLoop(loop, context, labels),
                ILabelledLoop loop => RunNow(() => loop.Run(context, labels)),
                _ => Run(statement.Body, context),
            };
            foreach (Suspension suspension in body) yield return suspension;

            if (context.Jump == Jump.None || context.JumpLabel != statement.Label) yield break;
            if (context.Jump == Jump.Continue)
                throw new Exception($"'continue {statement.Label}' must refer to a loop");
            context.ClearJump();
        }

        private static IEnumerable<Suspension> RunNow(Action action)
        {
            action();
            return none;
        }

        private static IEnumerable<Suspension> RunLoop(ILabelledLoop loop, Context context, IReadOnlyCollection<string> labels) => loop switch
        {
            WhileLoop whileLoop => RunWhile(whileLoop, context, labels),
            DoWhile doWhile => RunDoWhile(doWhile, context, labels),
            ForLoop forLoop => RunFor(forLoop, context, labels),
            ForEachLoop forEach => RunForEach(forEach, context, labels),
            _ => throw Unsupported(loop),
        };

        /// <summary>See <see cref="WhileLoop.Run(Context, IReadOnlyCollection{string})"/>.</summary>
        private static IEnumerable<Suspension> RunWhile(WhileLoop loop, Context context, IReadOnlyCollection<string> labels)
        {
            Slot<IValue> condition = new Slot<IValue>(UndefinedValue.Instance);
            while (true)
            {
                foreach (Suspension suspension in Evaluate(loop.Condition, context, condition)) yield return suspension;
                if (!condition.Value.AsBool()) yield break;
                foreach (Suspension suspension in Run(loop.Body, context)) yield return suspension;
                if (LoopControl.ShouldExit(context, labels)) yield break;
            }
        }

        /// <summary>See <see cref="DoWhile.Run(Context, IReadOnlyCollection{string})"/>.</summary>
        private static IEnumerable<Suspension> RunDoWhile(DoWhile loop, Context context, IReadOnlyCollection<string> labels)
        {
            Slot<IValue> condition = new Slot<IValue>(UndefinedValue.Instance);
            do
            {
                foreach (Suspension suspension in Run(loop.Body, context)) yield return suspension;
                if (LoopControl.ShouldExit(context, labels)) yield break;
                foreach (Suspension suspension in Evaluate(loop.Condition, context, condition)) yield return suspension;
            }
            while (condition.Value.AsBool());
        }

        /// <summary>See <see cref="ForLoop.Run(Context, IReadOnlyCollection{string})"/>.</summary>
        private static IEnumerable<Suspension> RunFor(ForLoop loop, Context context, IReadOnlyCollection<string> labels)
        {
            Context loopContext = new Context(context);
            string[] perIteration = Array.Empty<string>();
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            switch (loop.Initialiser)
            {
                case VariableDeclaration declaration:
                    if (declaration.IsLexical)
                    {
                        perIteration = declaration.Names.ToArray();
                        VariableDeclaration.Hoist(loopContext, perIteration);
                    }
                    foreach (Suspension suspension in Declare(declaration, loopContext)) yield return suspension;
                    break;
                case IExpression expression:
                    foreach (Suspension suspension in Evaluate(expression, loopContext, value)) yield return suspension;
                    break;
            }

            Context iteration = perIteration.Length > 0 ? loopContext.CopyForIteration(perIteration) : loopContext;
            while (true)
            {
                if (loop.Condition is not null)
                {
                    foreach (Suspension suspension in Evaluate(loop.Condition, iteration, value)) yield return suspension;
                    if (!value.Value.AsBool()) yield break;
                }

                foreach (Suspension suspension in Run(loop.Body, iteration)) yield return suspension;
                if (LoopControl.ShouldExit(iteration, labels))
                {
                    context.TakeInterruption(iteration);
                    yield break;
                }
                if (perIteration.Length > 0) iteration = iteration.CopyForIteration(perIteration);
                if (loop.Step is not null)
                    foreach (Suspension suspension in Evaluate(loop.Step, iteration, value)) yield return suspension;
            }
        }

        /// <summary>See <see cref="ForEachLoop.Run(Context, IReadOnlyCollection{string})"/>.</summary>
        private static IEnumerable<Suspension> RunForEach(ForEachLoop loop, Context context, IReadOnlyCollection<string> labels)
        {
            if (loop is ForAwaitLoop forAwait)
            {
                foreach (Suspension suspension in RunForAwait(forAwait, context, labels)) yield return suspension;
                yield break;
            }

            Slot<IValue> source = new Slot<IValue>(UndefinedValue.Instance);
            IEnumerable<IValue> items;
            switch (loop)
            {
                case ForOfLoop forOf:
                    foreach (Suspension suspension in Evaluate(forOf.Iterable, context, source)) yield return suspension;
                    items = Iteration.Values(source.Value, forOf.Iterable, "looped over with for…of");
                    break;
                case ForInLoop forIn:
                    foreach (Suspension suspension in Evaluate(forIn.Object, context, source)) yield return suspension;
                    items = Iteration.Keys(source.Value);
                    break;
                default:
                    throw Unsupported(loop);
            }

            // If the generator is abandoned part-way, disposing it disposes this loop, which closes the items' iterator.
            foreach (IValue item in items)
            {
                Context scope = loop.Binding.Bind(context, item);
                foreach (Suspension suspension in Run(loop.Body, scope)) yield return suspension;
                if (LoopControl.ShouldExit(scope, labels))
                {
                    if (scope != context) context.TakeInterruption(scope);
                    yield break;
                }
            }
        }

        /// <summary>
        /// <c>for await (binding of iterable)</c> (see <see cref="ForAwaitLoop"/>). With an async iterator, each
        /// <c>next()</c> is awaited; with an ordinary iterable, each item is. Leaving the loop early (<c>break</c>,
        /// <c>return</c>) calls the async iterator's <c>return()</c>, and awaits it.
        /// </summary>
        private static IEnumerable<Suspension> RunForAwait(ForAwaitLoop loop, Context context, IReadOnlyCollection<string> labels)
        {
            Slot<IValue> source = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension suspension in Evaluate(loop.Iterable, context, source)) yield return suspension;

            IValue? iterator = null, nextMethod = null;
            IEnumerator<IValue>? items = null;
            if (source.Value[SymbolValue.AsyncIterator] is IFunction asyncIterator)
            {
                iterator = asyncIterator.Call(source.Value, Array.Empty<IValue>());
                nextMethod = iterator[new StringValue("next")];
                if (nextMethod is not IFunction)
                    throw new ScriptException(new ErrorValue("TypeError", "The async iterator has no next method"));
            }
            else
            {
                items = Iteration.Values(source.Value, loop.Iterable, "looped over with for await").GetEnumerator();
            }

            bool finished = false;
            try
            {
                while (true)
                {
                    IValue item;
                    Suspension step;
                    if (iterator is not null)
                    {
                        step = new Suspension(SuspensionKind.Await, ((IFunction)nextMethod!).Call(iterator, Array.Empty<IValue>()));
                        yield return step;
                        IValue result = step.Result();
                        if (!PropertyAccess.IsObject(result))
                            throw new ScriptException(new ErrorValue("TypeError", $"Iterator result {ValueFormatter.FormatNested(result)} is not an object"));
                        if (result[new StringValue("done")].AsBool())
                        {
                            finished = true;
                            yield break;
                        }
                        item = result[new StringValue("value")];
                    }
                    else
                    {
                        if (!items!.MoveNext())
                        {
                            finished = true;
                            yield break;
                        }
                        step = new Suspension(SuspensionKind.Await, items.Current);
                        yield return step;
                        item = step.Result();
                    }

                    Context scope = loop.Binding.Bind(context, item);
                    foreach (Suspension suspension in Run(loop.Body, scope)) yield return suspension;
                    if (LoopControl.ShouldExit(scope, labels))
                    {
                        if (scope != context) context.TakeInterruption(scope);
                        // Leaving early closes the iterator, and waits for it to finish closing.
                        finished = true;
                        if (iterator is not null && iterator[new StringValue("return")] is IFunction close)
                        {
                            Suspension closing = new Suspension(SuspensionKind.Await, close.Call(iterator, Array.Empty<IValue>()));
                            yield return closing;
                            closing.Result();
                        }
                        yield break;
                    }
                }
            }
            finally
            {
                items?.Dispose();
                // An exception in the body closes the iterator too, though nothing waits for it.
                if (!finished && iterator is not null && iterator[new StringValue("return")] is IFunction close)
                {
                    try { close.Call(iterator, Array.Empty<IValue>()); }
                    catch (ScriptException) { }
                }
            }
        }

        /// <summary>See <see cref="Switch.Run"/>.</summary>
        private static IEnumerable<Suspension> RunSwitch(Switch choice, Context context)
        {
            if (choice.Clauses.Count(clause => clause.IsDefault) > 1)
                throw new Exception("A switch can't have more than one default clause");

            Context scope = new Context(context);
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension suspension in Evaluate(choice.Value, scope, value)) yield return suspension;
            VariableDeclaration.Hoist(scope, choice.LexicalNames);

            int start = -1;
            Slot<IValue> test = new Slot<IValue>(UndefinedValue.Instance);
            for (int i = 0; i < choice.Clauses.Count && start < 0; i++)
            {
                if (choice.Clauses[i].Test is not IExpression expression) continue;
                foreach (Suspension suspension in Evaluate(expression, scope, test)) yield return suspension;
                if (Operations.StrictlyEquals(value.Value, test.Value)) start = i;
            }
            for (int i = 0; i < choice.Clauses.Count && start < 0; i++)
            {
                if (choice.Clauses[i].IsDefault) start = i;
            }
            if (start < 0) yield break;

            for (int i = start; i < choice.Clauses.Count; i++)
            {
                foreach (IBlock statement in choice.Clauses[i].Statements)
                {
                    foreach (Suspension suspension in Run(statement, scope)) yield return suspension;
                    if (!scope.Interrupted) continue;

                    if (scope.Jump == Jump.Break && scope.JumpLabel is null && scope.Return is null) yield break;
                    context.TakeInterruption(scope);
                    yield break;
                }
            }
        }

        /// <summary>
        /// See <see cref="Try.Run"/>. C# doesn't allow <c>yield return</c> inside a <c>try</c> with a <c>catch</c>, so the
        /// body is stepped by <see cref="Guard"/>, which catches what each step throws.
        /// </summary>
        private static IEnumerable<Suspension> RunTry(Try attempt, Context context)
        {
            Slot<Exception?> thrown = new Slot<Exception?>(null);
            int depth = CallStack.Depth;
            foreach (Suspension suspension in Guard(() => Run(attempt.Body, context), thrown)) yield return suspension;
            CallStack.TrimTo(depth);

            // An exception still to be rethrown once the finally block has run. generator.return(v) isn't caught, but
            // its finally blocks still run.
            Exception? pending = null;
            if (thrown.Value is Exception exception)
            {
                if (attempt.Catch is not null && exception is not GeneratorReturn)
                {
                    Slot<Exception?> fromCatch = new Slot<Exception?>(null);
                    foreach (Suspension suspension in Guard(() => RunCatch(attempt.Catch, context, exception), fromCatch)) yield return suspension;
                    CallStack.TrimTo(depth);
                    pending = fromCatch.Value;
                }
                else
                {
                    pending = exception;
                }
            }

            if (attempt.Finally is not null)
            {
                IValue? pendingReturn = context.Return;
                Jump pendingJump = context.Jump;
                string? pendingLabel = context.JumpLabel;
                context.Return = null;
                context.ClearJump();

                foreach (Suspension suspension in Run(attempt.Finally.Body, context)) yield return suspension;
                if (context.Interrupted) yield break;

                context.Return = pendingReturn;
                context.SetJump(pendingJump, pendingLabel);
            }

            if (pending is not null) ExceptionDispatchInfo.Capture(pending).Throw();
        }

        /// <summary>See <see cref="CatchClause.Run"/>.</summary>
        private static IEnumerable<Suspension> RunCatch(CatchClause clause, Context context, Exception exception)
        {
            Context catchContext = new Context(context);
            clause.Binding?.Bind(catchContext, ScriptException.ToValue(exception));
            foreach (Suspension suspension in Run(clause.Body, catchContext)) yield return suspension;
            context.TakeInterruption(catchContext);
        }

        /// <summary>Steps <paramref name="steps"/>, passing on its pauses, and stops at the first exception, which it puts in <paramref name="thrown"/>.</summary>
        private static IEnumerable<Suspension> Guard(Func<IEnumerable<Suspension>> steps, Slot<Exception?> thrown)
        {
            IEnumerator<Suspension>? enumerator = null;
            try
            {
                while (true)
                {
                    bool more;
                    try
                    {
                        enumerator ??= steps().GetEnumerator();
                        more = enumerator.MoveNext();
                    }
                    catch (Exception exception)
                    {
                        thrown.Value = exception;
                        more = false;
                    }

                    if (!more) break;
                    yield return enumerator!.Current;
                }
            }
            finally
            {
                enumerator?.Dispose();
            }
        }

        /// <summary>The error for a <c>yield</c> or <c>await</c> somewhere the resumable interpreter doesn't handle.</summary>
        private static ScriptException Unsupported(object node) =>
            new ScriptException(new ErrorValue("SyntaxError", $"yield and await aren't supported inside {Describe(node)}"));

        private static string Describe(object node) => node switch
        {
            Operators.Arithmetic.UpdateOperation => "++ or --",
            Delete => "delete",
            TaggedTemplate => "a tagged template",
            IBindingPattern or IAssignmentTarget => "a destructuring pattern",
            _ => "this kind of expression (" + node.GetType().Name + ")",
        };
    }
}
