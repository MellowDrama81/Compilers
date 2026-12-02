using Mellow.Compilers.Rules;
using System;
using System.Linq;

namespace Mellow.Compilers.Parsers
{
    /// <summary>Tries each implementation of an interface (or abstract class) in parallel.</summary>
    public class TypeParser : BaseParser
    {
        // The implementations still alive, in their original order.
        private BaseParser[]? parsers;

        public TypeParser(Type type)
        {
            Type = type;
            parsers = null;
        }

        public Type Type { get; }

        protected override BaseParser[] Children => parsers!;

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers is null)
            {
                // Only the implementations that can start with this, the first character (see FirstCharacters).
                Type[] implementations = FirstCharacters.Implementations(Type, context.Character);
                parsers = new BaseParser[implementations.Length];
                for (int i = 0; i < implementations.Length; i++)
                    parsers[i] = context.GetClassParser(implementations[i]);
            }
            else
                parsers = WithoutInvalid(parsers);
        }

        protected override ParserStatus DetermineStatus() => BestStatus(parsers!);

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
