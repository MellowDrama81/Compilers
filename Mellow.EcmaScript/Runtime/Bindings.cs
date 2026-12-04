using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private void Bind(IExpressionSyntax pattern, IValue value, Frame frame, EnvironmentRecord? environment)
    {
        using IEnumerator<Suspension> steps = BindResumable(pattern, value, frame, environment).GetEnumerator();
        if (steps.MoveNext()) throw new InvalidOperationException("Synchronous binding initialization cannot suspend.");
    }

    private IEnumerable<Suspension> BindResumable(IExpressionSyntax pattern, IValue value, Frame frame,
        EnvironmentRecord? environment, Reference? target = null)
    {
        StackGuard.Check();
        switch (pattern)
        {
            case AssignmentSyntax { Operator.Value: "=" } assignment:
                Slot<Reference?> destination = new(target);
                if (target is null)
                    foreach (Suspension step in PrepareBinding(assignment.Left, frame, environment, destination)) yield return step;
                if (value is UndefinedValue)
                {
                    Slot<IValue> initialized = new(value);
                    foreach (Suspension step in EvaluateResumable(assignment.Right, frame, initialized,
                        (assignment.Left as IdentifierSyntax)?.Token.Value)) yield return step;
                    value = initialized.Value;
                }
                foreach (Suspension step in BindResumable(assignment.Left, value, frame, environment, destination.Value)) yield return step;
                break;
            case ObjectSyntax obj:
                foreach (Suspension step in BindObject(obj, value, frame, environment)) yield return step;
                break;
            case ArraySyntax array:
                IteratorRecord iterator = IteratorRecord.Open(value);
                Slot<ExceptionDispatchInfo?> abrupt = new(null);
                foreach (Suspension step in Capture(BindArray(iterator, array, frame, environment), abrupt)) yield return step;
                if (abrupt.Value is { SourceException: not GeneratorReturn }) iterator.CloseAfterThrow();
                else iterator.Close();
                abrupt.Value?.Throw();
                break;
            case IdentifierSyntax name when environment is not null:
                environment.Initialize(name.Token.Value!, value);
                break;
            default:
                if (target is null)
                {
                    Slot<object> reference = new(UndefinedValue.Instance);
                    foreach (Suspension step in EvaluateResumableReference(pattern, frame, reference)) yield return step;
                    target = RequireReference(reference.Value);
                }
                target.Set(value);
                break;
        }
    }

    private IEnumerable<Suspension> PrepareBinding(IExpressionSyntax pattern, Frame frame,
        EnvironmentRecord? environment, Slot<Reference?> target)
    {
        if (pattern is AssignmentSyntax assignment) pattern = assignment.Left;
        target.Value = null;
        if (environment is not null || pattern is ObjectSyntax or ArraySyntax) yield break;
        Slot<object> reference = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumableReference(pattern, frame, reference)) yield return step;
        target.Value = RequireReference(reference.Value);
    }

    private IEnumerable<Suspension> BindObject(ObjectSyntax obj, IValue value, Frame frame, EnvironmentRecord? environment)
    {
        if (Operations.IsNullish(value)) throw EnvironmentRecord.Error("TypeError", "Cannot destructure null or undefined");
        HashSet<IValue> keys = [];
        Slot<IValue> key = new(UndefinedValue.Instance);
        Slot<Reference?> target = new(null);
        foreach (ObjectPropertySyntax property in obj.Properties)
        {
            IExpressionSyntax pattern = property.InitializedName ?? property.Value!;
            if (property.Spread is not null)
            {
                foreach (Suspension step in PrepareBinding(pattern, frame, environment, target)) yield return step;
                ObjectValue rest = Realm.NewObject();
                CopyProperties(rest, value, keys);
                foreach (Suspension step in BindResumable(pattern, rest, frame, environment, target.Value)) yield return step;
                continue;
            }
            foreach (Suspension step in ReadResumablePropertyKey(property.Name!, frame, key)) yield return step;
            foreach (Suspension step in PrepareBinding(pattern, frame, environment, target)) yield return step;
            keys.Add(key.Value);
            IValue item = PropertyAccess.Get(value, key.Value, value);
            if (item is UndefinedValue && property.InitializedName is { } name)
            {
                Slot<IValue> initialized = new(item);
                foreach (Suspension step in EvaluateResumable(property.Value!, frame, initialized, name.Token.Value)) yield return step;
                item = initialized.Value;
            }
            foreach (Suspension step in BindResumable(pattern, item, frame, environment, target.Value)) yield return step;
        }
    }

    private IEnumerable<Suspension> BindArray(IteratorRecord iterator, ArraySyntax array, Frame frame, EnvironmentRecord? environment)
    {
        Slot<Reference?> target = new(null);
        foreach (ArrayElementSyntax element in array.Elements)
        {
            if (element.Argument is not { } argument)
            {
                iterator.TryStep(out _, readValue: false);
                continue;
            }
            foreach (Suspension step in PrepareBinding(argument.Value, frame, environment, target)) yield return step;
            IValue item;
            if (argument.Spread is null) iterator.TryStep(out item);
            else
            {
                List<IValue> remaining = [];
                while (iterator.TryStep(out IValue next)) remaining.Add(next);
                item = new ListValue(remaining);
            }
            foreach (Suspension step in BindResumable(argument.Value, item, frame, environment, target.Value)) yield return step;
        }
    }
}
