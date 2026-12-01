using System;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter)]
    public class LiteralAttribute : Attribute
    {
        public LiteralAttribute(string value)
        {
            Value = value;
        }

        public string Value { get; }

        /// <summary>
        /// Characters that mustn't come straight after the literal. With <c>[Literal("+", NotFollowedBy = "+")]</c>,
        /// <c>a+++b</c> can only be read as <c>a++ + b</c>, not <c>a + ++b</c>: the longest operator wins, as in
        /// JavaScript. Like a <see cref="KeywordAttribute"/>, the literal completes on condition (see
        /// <see cref="Parsers.BaseParser.Lookahead"/>). Only for <see cref="Token"/> parameters.
        /// </summary>
        public string? NotFollowedBy { get; set; }
    }
}
