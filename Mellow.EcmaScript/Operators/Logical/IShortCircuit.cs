namespace Mellow.EcmaScript.Operators.Logical
{
    /// <summary>
    /// Precedence level: <c>||</c> or <c>??</c>, which sit side by side rather than one above the other. As in
    /// JavaScript, <c>??</c> can't be mixed with <c>&amp;&amp;</c> or <c>||</c> without brackets, so neither can be
    /// an operand of the other: <c>a || b ?? c</c> doesn't parse, but <c>(a || b) ?? c</c> does.
    /// </summary>
    public interface IShortCircuit : IResolvable
    {
    }
}
