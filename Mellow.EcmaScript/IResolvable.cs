using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// Any expression, including the comma operator: <c>a = 1, b = 2</c>. It's what statements, conditions, brackets
    /// and indexes take. Lists separated by commas (arguments, elements, properties, parameter defaults) take an
    /// <see cref="IResolvable"/> instead, the level above, so that their commas aren't read as the operator.
    /// </summary>
    public interface IExpression : ISourceNode
    {
        IValue Resolve(Context context);
    }

    /// <summary>Precedence level: assignment and <c>? :</c>, and everything that binds more tightly; any expression but a comma operator.</summary>
    public interface IResolvable : IExpression
    {
    }
}
