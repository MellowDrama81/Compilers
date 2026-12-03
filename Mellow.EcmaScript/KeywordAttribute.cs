namespace Mellow.EcmaScript
{
    /// <summary>A script keyword ends only at a boundary in a JavaScript identifier.</summary>
    internal sealed class KeywordAttribute(string value) : Mellow.Compilers.KeywordAttribute(value, "$");
}
