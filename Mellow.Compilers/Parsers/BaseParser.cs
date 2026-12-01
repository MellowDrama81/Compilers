using Mellow.Compilers.Rules;
using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Security;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public abstract class BaseParser
    {
        // A number rather than a Guid: parsers are created for every rule at every position, and a Guid is slow to make.
        private static int lastID;
        /// <summary>Tells parsers apart when debugging.</summary>
        public readonly int ID = Interlocked.Increment(ref lastID);
        private static int indent = 0;
        public static string INDENT => String.Join("", Enumerable.Repeat(" ", indent));

        private int writeIndex = -1;
        private int prepareIndex = -1;

        public ParserStatus Status { get; private set; } = ParserStatus.Valid;

        /// <summary>
        /// The parsers to prepare and write next: every live child, once <see cref="PrepareChildren"/> has dropped the
        /// invalid ones. An array, iterated with a for loop, since this is read twice per parser per character and an
        /// enumerator would be an allocation each time.
        /// </summary>
        protected abstract BaseParser[] Children { get; }

        protected abstract void PrepareChildren(ref ParserContext context);

        /// <summary>
        /// <paramref name="parsers"/> without the invalid ones, keeping their order; the same array if none is invalid.
        /// A parser that's invalid stays so (it's never written again), so it can be dropped for good.
        /// </summary>
        protected static T[] WithoutInvalid<T>(T[] parsers) where T : BaseParser
        {
            int live = 0;
            foreach (T parser in parsers)
                if (parser.Status != ParserStatus.Invalid) live++;
            if (live == parsers.Length) return parsers;

            T[] result = new T[live];
            int index = 0;
            foreach (T parser in parsers)
                if (parser.Status != ParserStatus.Invalid) result[index++] = parser;
            return result;
        }

        /// <summary>Complete if any of <paramref name="parsers"/> is, otherwise valid if any is, otherwise invalid.</summary>
        protected static ParserStatus BestStatus(BaseParser[] parsers)
        {
            ParserStatus best = ParserStatus.Invalid;
            foreach (BaseParser parser in parsers)
            {
                if (parser.Status == ParserStatus.Complete) return ParserStatus.Complete;
                if (parser.Status == ParserStatus.Valid) best = ParserStatus.Valid;
            }
            return best;
        }

        /// <summary>
        /// The complete one of <paramref name="parsers"/> to read: the first with no condition on what follows if there
        /// is one, so the value read is never one whose condition fails while another alternative's holds.
        /// </summary>
        protected static BaseParser? ChooseComplete(BaseParser[]? parsers)
        {
            if (parsers is null) return null;

            BaseParser? conditional = null;
            foreach (BaseParser parser in parsers)
            {
                if (parser.Status != ParserStatus.Complete) continue;
                if (parser.Lookahead is null) return parser;
                conditional ??= parser;
            }
            return conditional;
        }
        protected abstract void Write(char character);
        protected abstract ParserStatus DetermineStatus();

        public void Prepare(ParserContext context)
        {
            if (context.Index == prepareIndex) return;

            prepareIndex = context.Index;
            PrepareChildren(ref context);
            BaseParser[] children = Children;
            for (int i = 0; i < children.Length; i++)
                children[i].Prepare(context);
        }

        public void Write(ParserContext context)
        {
            if (context.Index == writeIndex) 
            {
                //Console.WriteLine($"{INDENT}{this} ({ID}): {context.Index} '{context.Character}' - SKIP: Status:{Status}");
                return;
            }

            //Console.WriteLine($"{INDENT}{this} ({ID}): {context.Index} '{context.Character}' - Before: Status:{Status}");
            Status = ParserStatus.Valid;
            //indent++;
            writeIndex = context.Index;
            Write(context.Character);
            BaseParser[] children = Children;
            for (int i = 0; i < children.Length; i++)
                children[i].Write(context);
            // The status isn't worked out here: SettleStatuses resets and works out every written parser's once they're all written.
            context.Written.Add(this);
            //indent--;
            //Console.WriteLine($"{INDENT}{this} ({ID}): {context.Index} '{context.Character}' - After: Status:{Status}");
        }

        private int readIndex = -1;
        private object? readValue;

        /// <summary>
        /// The value parsed so far. It's remembered until the next character is written: every rule that could continue
        /// from a completed child reads it, and reading builds the node, so without this the same node would be built
        /// many times over (once per operator that could follow an expression, for instance).
        /// </summary>
        public object Read()
        {
            if (readIndex == writeIndex && readValue is not null) return readValue;

            readValue = ReadValue();
            readIndex = writeIndex;
            return readValue;
        }

        /// <summary>Builds the value parsed so far, for <see cref="Read"/>.</summary>
        protected abstract object ReadValue();

        private int lookaheadIndex = -1;
        private Rule? lookahead;
        private bool computingLookahead;

        /// <summary>
        /// While <see cref="Status"/> is Complete: characters that mustn't come next for the completion to stand, or
        /// null if anything may follow. Set by <see cref="KeywordAttribute"/> tokens and passed up by the rules that
        /// end with them. Describes the alternative <see cref="Read"/> would return.
        /// </summary>
        /// <remarks>
        /// It's only read once a character's statuses have settled, so it's computed at most once per character:
        /// working it out asks the complete children for theirs, and without this the same questions would be asked
        /// again and again down the tree. A cycle back to a parser already being asked is treated as unconditional.
        /// </remarks>
        public Rule? Lookahead
        {
            get
            {
                if (lookaheadIndex == writeIndex) return lookahead;
                if (computingLookahead) return null;

                computingLookahead = true;
                try
                {
                    lookahead = DetermineLookahead();
                    lookaheadIndex = writeIndex;
                }
                finally
                {
                    computingLookahead = false;
                }
                return lookahead;
            }
        }

        protected virtual Rule? DetermineLookahead() => null;

        internal void ResetStatus() => Status = ParserStatus.Invalid;

        /// <summary>Recomputes <see cref="Status"/> from the children's current statuses. Returns true if it changed.</summary>
        internal bool RefreshStatus()
        {
            ParserStatus status = DetermineStatus();
            if (status == Status) return false;
            Status = status;
            return true;
        }
    }
}
