using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Something that can be both read and assigned: a variable, <c>obj.name</c> or <c>list[i]</c>.</summary>
    public interface IAssignableResolvable : IAssignable, IResolvable
    {
        /// <summary>
        /// Reads the current value, passes it to <paramref name="compute"/>, and assigns what that returns, unless it
        /// returns <c>null</c>, which leaves the value alone. Returns the value left in place. The object and key are
        /// evaluated once, so in <c>list[i++] += 1</c> or <c>list[f()]++</c>, <c>i++</c> and <c>f()</c> run once, as in
        /// JavaScript. <paramref name="compute"/> runs between the read and the write, which is when the right-hand
        /// side of a compound assignment is evaluated.
        /// </summary>
        IValue Update(Context context, Func<IValue, IValue?> compute);
    }
}
