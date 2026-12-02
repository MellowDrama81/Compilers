using Mellow.Compilers.Rules;
using System;
using System.Linq;

namespace Mellow.Compilers.Parsers
{
    /// <summary>
    /// Tries each <see cref="NonterminalAttribute"/> constructor of a class in parallel. A class with only one is parsed by
    /// a <see cref="ConstructorParser"/> directly (see <see cref="ParserContext.GetClassParser"/>).
    /// </summary>
    public class ClassParser : BaseParser
    {
        // The constructors still alive, in their original order.
        private BaseParser[] parsers;

        public ClassParser(Type type)
        {
            Type = type;
            parsers = ParserHelpers.GetNonterminalConstructors(type).Select(constructor => new ConstructorParser(type, constructor)).ToArray();
        }

        public Type Type { get; }

        protected override BaseParser[] Children => parsers;

        protected override void PrepareChildren(ref ParserContext context)
        {
            parsers = WithoutInvalid(parsers);
        }

        protected override ParserStatus DetermineStatus() => BestStatus(parsers);

        protected override void Write(char character)
        {
        }

        protected override object ReadValue()
        {
            BaseParser? completeParser = ChooseComplete(parsers);

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }

        protected override Rule? DetermineLookahead() => ChooseComplete(parsers)?.Lookahead;

        protected override int DetermineCost() => ChooseComplete(parsers)?.Cost ?? 0;

        public override string ToString() => Type.Name;
    }
}
