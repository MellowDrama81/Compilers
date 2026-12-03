using System.Text;
using Mellow.EcmaScript.Initialisers;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Operators.Assignment;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Coroutines
{
    internal static partial class Resumable
    {
        /// <summary>
        /// Evaluates an expression that may pause, leaving its value in <paramref name="result"/>. Operands are evaluated
        /// in the same order as <see cref="IExpression.Resolve"/> does, so a value read before an <c>await</c>
        /// (<c>total += await next()</c> reads <c>total</c> first) is read before it here too.
        /// </summary>
        public static IEnumerable<Suspension> Evaluate(IExpression expression, Context context, Slot<IValue> result)
        {
            if (!Suspendable.Contains(expression))
            {
                result.Value = expression.Resolve(context);
                return none;
            }

            return expression switch
            {
                Yield yield => EvaluateYield(yield, context, result),
                YieldDelegate delegation => EvaluateYieldDelegate(delegation, context, result),
                Await awaiting => EvaluateAwait(awaiting, context, result),
                Brackets brackets => Evaluate(brackets.Child, context, result),
                CommaOperation comma => EvaluateComma(comma, context, result),
                TernaryOperation ternary => EvaluateTernary(ternary, context, result),
                LogicalAnd or LogicalOr or NullishCoalescing => EvaluateShortCircuit((BinaryOperation)expression, context, result),
                BinaryOperation binary => EvaluateBinary(binary, context, result),
                UnaryOperation unary => EvaluateUnary(unary, context, result),
                Assign assign => EvaluateAssign(assign, context, result),
                OperationAssign compound => EvaluateCompound(compound, context, result),
                ArrayInitialiser array => EvaluateArray(array, context, result),
                ObjectInitialiser obj => EvaluateObject(obj, context, result),
                TemplateInitialiser template => EvaluateTemplate(template, context, result),
                New construction => EvaluateNew(construction, context, result),
                IPostfix postfix when postfix is MemberAccess or Index or Call or OptionalMemberAccess or OptionalIndex or SuperMember
                        or PrivateMemberAccess or OptionalPrivateMemberAccess =>
                    EvaluateChain(postfix, context, result),
                _ => throw Unsupported(expression),
            };
        }

        private static IEnumerable<Suspension> EvaluateYield(Yield yield, Context context, Slot<IValue> result)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            if (yield.Value is not null)
                foreach (Suspension step in Evaluate(yield.Value, context, value)) yield return step;

            Suspension suspension = new Suspension(SuspensionKind.Yield, value.Value);
            yield return suspension;
            result.Value = suspension.Result();
        }

        /// <summary>
        /// <c>yield* iterable</c>. A generator is driven directly, so what's sent in with <c>next</c>, <c>throw</c> and
        /// <c>return</c> reaches it; its return value is the result. Anything else iterable just has its items yielded.
        /// </summary>
        private static IEnumerable<Suspension> EvaluateYieldDelegate(YieldDelegate delegation, Context context, Slot<IValue> result)
        {
            Slot<IValue> source = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension step in Evaluate(delegation.Value, context, source)) yield return step;
            foreach (Suspension step in DelegateYield(source.Value, delegation.Value, result)) yield return step;
        }

        internal static IEnumerable<Suspension> DelegateYield(IValue source, object expression, Slot<IValue> result)
        {
            if (source is GeneratorValue inner)
            {
                ResumeKind kind = ResumeKind.Next;
                IValue sent = UndefinedValue.Instance;
                while (true)
                {
                    (IValue value, bool done) = inner.Resume(kind, sent);
                    if (done)
                    {
                        // The inner generator finished because it was told to return, so this one returns too.
                        if (kind == ResumeKind.Return) throw new GeneratorReturn(value);
                        result.Value = value;
                        yield break;
                    }

                    Suspension suspension = new Suspension(SuspensionKind.Yield, value);
                    yield return suspension;
                    kind = suspension.ResumeKind;
                    sent = suspension.ResumeValue;
                }
            }

            using IEnumerator<IValue> items = Iteration.Values(source, expression, "delegated to with yield*").GetEnumerator();
            while (items.MoveNext())
            {
                Suspension suspension = new Suspension(SuspensionKind.Yield, items.Current);
                yield return suspension;
                if (suspension.ResumeKind != ResumeKind.Next) suspension.Result();
            }
            result.Value = UndefinedValue.Instance;
        }

        private static IEnumerable<Suspension> EvaluateAwait(Await awaiting, Context context, Slot<IValue> result)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension step in Evaluate(awaiting.Value, context, value)) yield return step;

            Suspension suspension = new Suspension(SuspensionKind.Await, value.Value);
            yield return suspension;
            result.Value = suspension.Result();
        }

        private static IEnumerable<Suspension> EvaluateComma(CommaOperation comma, Context context, Slot<IValue> result)
        {
            foreach (Suspension step in Evaluate(comma.Left, context, result)) yield return step;
            foreach (Suspension step in Evaluate(comma.Right, context, result)) yield return step;
        }

        private static IEnumerable<Suspension> EvaluateTernary(TernaryOperation ternary, Context context, Slot<IValue> result)
        {
            foreach (Suspension step in Evaluate(ternary.Condition, context, result)) yield return step;
            IResolvable branch = result.Value.AsBool() ? ternary.IfTrue : ternary.IfFalse;
            foreach (Suspension step in Evaluate(branch, context, result)) yield return step;
        }

        /// <summary><c>&amp;&amp;</c>, <c>||</c> and <c>??</c>: the right side is only evaluated if the left doesn't decide.</summary>
        private static IEnumerable<Suspension> EvaluateShortCircuit(BinaryOperation operation, Context context, Slot<IValue> result)
        {
            foreach (Suspension step in Evaluate(operation.Left, context, result)) yield return step;
            bool decided = operation switch
            {
                LogicalAnd => !result.Value.AsBool(),
                LogicalOr => result.Value.AsBool(),
                _ => !Operations.IsNullish(result.Value),
            };
            if (decided) yield break;
            foreach (Suspension step in Evaluate(operation.Right, context, result)) yield return step;
        }

        private static IEnumerable<Suspension> EvaluateBinary(BinaryOperation operation, Context context, Slot<IValue> result)
        {
            Slot<IValue> left = new Slot<IValue>(UndefinedValue.Instance), right = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension step in Evaluate(operation.Left, context, left)) yield return step;
            foreach (Suspension step in Evaluate(operation.Right, context, right)) yield return step;
            result.Value = operation.Apply(left.Value, right.Value);
        }

        private static IEnumerable<Suspension> EvaluateUnary(UnaryOperation operation, Context context, Slot<IValue> result)
        {
            foreach (Suspension step in Evaluate(operation.Child, context, result)) yield return step;
            result.Value = operation.Apply(result.Value);
        }

        /// <summary>
        /// <c>target = value</c>. As in JavaScript, a property's object and key are evaluated before the value; a
        /// destructuring pattern's targets, after it.
        /// </summary>
        private static IEnumerable<Suspension> EvaluateAssign(Assign assign, Context context, Slot<IValue> result)
        {
            Slot<IValue> owner = new Slot<IValue>(UndefinedValue.Instance), key = new Slot<IValue>(UndefinedValue.Instance);
            switch (assign.Left)
            {
                case MemberAccess member:
                    foreach (Suspension step in Evaluate(member.Target, context, owner)) yield return step;
                    key.Value = member.Key;
                    break;
                case Index index:
                    foreach (Suspension step in Evaluate(index.Target, context, owner)) yield return step;
                    foreach (Suspension step in Evaluate(index.Key, context, key)) yield return step;
                    break;
                case Variable:
                    break;
                default:
                    if (Suspendable.Contains(assign.Left)) throw Unsupported(assign.Left);
                    break;
            }

            foreach (Suspension step in Evaluate(assign.Right, context, result)) yield return step;

            if (assign.Left is MemberAccess or Index) owner.Value[key.Value] = result.Value;
            else assign.Left.Assign(context, result.Value);
        }

        /// <summary>
        /// <c>target += value</c> and the like, including <c>&amp;&amp;=</c>, <c>||=</c> and <c>??=</c>: the target is read
        /// before the value is evaluated, as <see cref="IAssignableResolvable.Update"/> does.
        /// </summary>
        private static IEnumerable<Suspension> EvaluateCompound(OperationAssign compound, Context context, Slot<IValue> result)
        {
            Slot<IValue> owner = new Slot<IValue>(UndefinedValue.Instance), key = new Slot<IValue>(UndefinedValue.Instance);
            IValue current;
            switch (compound.Left)
            {
                case Variable variable:
                    current = context[variable.Key];
                    break;
                case MemberAccess member:
                    foreach (Suspension step in Evaluate(member.Target, context, owner)) yield return step;
                    key.Value = member.Key;
                    current = owner.Value[key.Value];
                    break;
                case Index index:
                    foreach (Suspension step in Evaluate(index.Target, context, owner)) yield return step;
                    foreach (Suspension step in Evaluate(index.Key, context, key)) yield return step;
                    current = owner.Value[key.Value];
                    break;
                default:
                    throw Unsupported(compound.Left);
            }

            bool assigns = compound switch
            {
                LogicalAndAssign => current.AsBool(),
                LogicalOrAssign => !current.AsBool(),
                NullishAssign => Operations.IsNullish(current),
                _ => true,
            };
            if (!assigns)
            {
                result.Value = current;
                yield break;
            }

            Slot<IValue> right = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension step in Evaluate(compound.Right, context, right)) yield return step;
            IValue updated = compound is LogicalAndAssign or LogicalOrAssign or NullishAssign ? right.Value : compound.Apply(current, right.Value);

            if (compound.Left is Variable target) context[target.Key] = updated;
            else owner.Value[key.Value] = updated;
            result.Value = updated;
        }

        /// <summary>Call arguments and list items, with spreads: see <see cref="Element.ResolveAll"/>.</summary>
        private static IEnumerable<Suspension> EvaluateElements(IReadOnlyList<Element> elements, Context context, List<IValue> values)
        {
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Element element in elements)
            {
                foreach (Suspension step in Evaluate(element.Value, context, value)) yield return step;
                if (element.IsSpread) values.AddRange(Spread.Items(value.Value, element.Value));
                else values.Add(value.Value);
            }
        }

        private static IEnumerable<Suspension> EvaluateArray(ArrayInitialiser array, Context context, Slot<IValue> result)
        {
            List<IValue> items = new List<IValue>(array.Items.Count);
            foreach (Suspension step in EvaluateElements(array.Items, context, items)) yield return step;
            result.Value = new ListValue(items);
        }

        /// <summary>See <see cref="ObjectInitialiser.Resolve"/>.</summary>
        private static IEnumerable<Suspension> EvaluateObject(ObjectInitialiser initialiser, Context context, Slot<IValue> result)
        {
            ObjectValue obj = Realm.NewObject();
            Slot<IValue> key = new Slot<IValue>(UndefinedValue.Instance), value = new Slot<IValue>(UndefinedValue.Instance);
            foreach (PropertyDefinition property in initialiser.Properties)
            {
                switch (property)
                {
                    case DataProperty data when Suspendable.Contains(data):
                        if (data.Name.Computed is not null)
                            foreach (Suspension step in Evaluate(data.Name.Computed, context, key)) yield return step;
                        else
                            key.Value = data.Name.Key!;
                        foreach (Suspension step in Evaluate(data.Value, context, value)) yield return step;
                        obj.DefineOwn(key.Value, value.Value);
                        break;
                    case SpreadProperty spread when Suspendable.Contains(spread):
                        foreach (Suspension step in Evaluate(spread.Value, context, value)) yield return step;
                        foreach (KeyValuePair<IValue, IValue> copied in Spread.Properties(value.Value))
                            obj.DefineOwn(copied.Key, copied.Value);
                        break;
                    default:
                        property.Apply(context, obj);
                        break;
                }
            }
            result.Value = obj;
        }

        /// <summary>See <see cref="TemplateInitialiser.Resolve"/>.</summary>
        private static IEnumerable<Suspension> EvaluateTemplate(TemplateInitialiser template, Context context, Slot<IValue> result)
        {
            StringBuilder builder = new StringBuilder(template.Texts[0]);
            Slot<IValue> value = new Slot<IValue>(UndefinedValue.Instance);
            for (int index = 0; index < template.Substitutions.Count; index++)
            {
                foreach (Suspension step in Evaluate(template.Substitutions[index], context, value)) yield return step;
                builder.Append(value.Value.AsString());
                builder.Append(template.Texts[index + 1]);
            }
            result.Value = new StringValue(builder.ToString());
        }

        private static IEnumerable<Suspension> EvaluateNew(New construction, Context context, Slot<IValue> result)
        {
            Slot<IValue> callee = new Slot<IValue>(UndefinedValue.Instance);
            if (construction.Callee is Brackets brackets)
                foreach (Suspension step in Evaluate(brackets.Child, context, callee)) yield return step;
            else if (Suspendable.Contains(construction.Callee))
                throw Unsupported(construction.Callee);
            else
                callee.Value = construction.Callee.Resolve(context);

            List<IValue> arguments = new List<IValue>(construction.Arguments.Count);
            foreach (Suspension step in EvaluateElements(construction.Arguments, context, arguments)) yield return step;
            result.Value = New.Construct(callee.Value, arguments, construction.Callee, construction.Keyword);
        }

        private static IEnumerable<Suspension> EvaluateChain(IPostfix node, Context context, Slot<IValue> result)
        {
            Slot<IValue?> value = new Slot<IValue?>(null);
            Slot<IValue> owner = new Slot<IValue>(UndefinedValue.Instance);
            foreach (Suspension step in Link(node, context, value, owner)) yield return step;
            result.Value = Chain.End(value.Value);
        }

        /// <summary>
        /// A link of a member, index and call chain (see <see cref="Chain"/>): its value, or <c>null</c> if an optional
        /// link skipped the rest of the chain; and in <paramref name="owner"/>, the object a property was read from,
        /// which a call passes as <c>this</c>.
        /// </summary>
        private static IEnumerable<Suspension> Link(IPostfix node, Context context, Slot<IValue?> value, Slot<IValue> owner)
        {
            owner.Value = UndefinedValue.Instance;
            if (!Suspendable.Contains(node))
            {
                if (node is IReference reference)
                {
                    value.Value = reference.ResolveReference(context, out IValue referenced);
                    owner.Value = referenced;
                }
                else
                {
                    value.Value = Chain.Resolve(node, context);
                }
                yield break;
            }

            Slot<IValue?> target = new Slot<IValue?>(null);
            Slot<IValue> unused = new Slot<IValue>(UndefinedValue.Instance);
            Slot<IValue> key = new Slot<IValue>(UndefinedValue.Instance);
            switch (node)
            {
                case MemberAccess member:
                    foreach (Suspension step in Link(member.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    value.Value = target.Value?[member.Key];
                    break;

                case OptionalMemberAccess member:
                    foreach (Suspension step in Link(member.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    value.Value = target.Value is null || Operations.IsNullish(target.Value) ? null : target.Value[member.Key];
                    break;

                case Index index:
                    foreach (Suspension step in Link(index.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    if (target.Value is null)
                    {
                        value.Value = null;
                        break;
                    }
                    foreach (Suspension step in Evaluate(index.Key, context, key)) yield return step;
                    value.Value = target.Value[key.Value];
                    break;

                case OptionalIndex index:
                    foreach (Suspension step in Link(index.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    if (target.Value is null || Operations.IsNullish(target.Value))
                    {
                        value.Value = null;
                        break;
                    }
                    foreach (Suspension step in Evaluate(index.Key, context, key)) yield return step;
                    value.Value = target.Value[key.Value];
                    break;

                case Call call:
                    Slot<IValue> thisValue = new Slot<IValue>(UndefinedValue.Instance);
                    foreach (Suspension step in Link(call.Target, context, target, thisValue)) yield return step;
                    if (call.Target is not IReference) thisValue.Value = UndefinedValue.Instance;
                    if (target.Value is null || call.Optional is not null && Operations.IsNullish(target.Value))
                    {
                        value.Value = null;
                        break;
                    }
                    if (target.Value is not IFunction function)
                        throw new Exception($"{call.Target} is not a function");

                    List<IValue> arguments = new List<IValue>(call.Arguments.Count);
                    foreach (Suspension step in EvaluateElements(call.Arguments, context, arguments)) yield return step;
                    int depth = CallStack.Enter(function, call.LeftBracket);
                    value.Value = function.Call(thisValue.Value, arguments);
                    CallStack.TrimTo(depth);
                    break;

                case PrivateMemberAccess member:
                    foreach (Suspension step in Link(member.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    value.Value = target.Value is null ? null : PrivateElements.Get(target.Value, PrivateName.Find(context, member.Name));
                    break;

                case OptionalPrivateMemberAccess member:
                    foreach (Suspension step in Link(member.Target, context, target, unused)) yield return step;
                    owner.Value = target.Value ?? UndefinedValue.Instance;
                    value.Value = target.Value is null || Operations.IsNullish(target.Value)
                        ? null
                        : PrivateElements.Get(target.Value, PrivateName.Find(context, member.Name));
                    break;

                case SuperMember:
                    throw Unsupported(node);

                default:
                    Slot<IValue> plain = new Slot<IValue>(UndefinedValue.Instance);
                    foreach (Suspension step in Evaluate(node, context, plain)) yield return step;
                    value.Value = plain.Value;
                    break;
            }
        }
    }
}
