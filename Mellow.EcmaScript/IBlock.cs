using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>A statement: anything that can appear inside a <see cref="Block"/>.</summary>
    public interface IBlock : ISourceNode
    {
        void Run(Context context);
    }

    /// <summary>
    /// A statement that can't swallow a following <c>else</c>. Only these may appear between <c>if (...)</c> and
    /// <c>else</c>, which removes the dangling-else ambiguity: <c>if (a) if (b) x; else y;</c> binds the
    /// <c>else</c> to the inner <c>if</c>.
    /// </summary>
    public interface IClosedBlock : IBlock
    {
    }

    /// <summary>A statement ending in an <c>if</c> with no <c>else</c>, so a following <c>else</c> would be ambiguous.</summary>
    public interface IOpenBlock : IBlock
    {
    }
}
