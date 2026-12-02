namespace Mellow.Compilers
{
    /// <summary>Marks a constructor as a grammar rule: its parameters, in order, are what the rule matches.</summary>
    [AttributeUsage(AttributeTargets.Constructor)]
    public class NonterminalAttribute : Attribute
    {
        /// <summary>
        /// How much this rule costs when the input can be read more than one way. The reading whose rules add up to
        /// the lowest cost wins; between readings that cost the same, which wins is arbitrary. Most rules cost 0 (the
        /// default). Give a rule a cost to make it a fallback: JavaScript's semicolon insertion, for instance, is a
        /// statement ending at a line break that costs 1, so <c>a = b</c> followed by <c>(c)</c> on the next line is read
        /// as one statement, a call, rather than two.
        /// </summary>
        public int Cost { get; set; }
    }

    /// <summary>
    /// The parameter must start on the same line as the end of the one before it: there's no line break between them,
    /// whatever the ignored text allows. For rules like JavaScript's <c>return value</c>, where a line break ends the
    /// statement instead. It has no effect on a rule's first parameter.
    /// </summary>
    /// <remarks>
    /// The check is on the parameter's first character that isn't whitespace: it must be on the same line as the last
    /// character before it that isn't whitespace. So a comment counts as part of the line it's on.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Parameter)]
    public class SameLineAttribute : Attribute
    {
    }
}
