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

        protected abstract IEnumerable<BaseParser> Children { get; }

        protected abstract void PrepareChildren(ref ParserContext context);
        protected abstract void Write(char character);
        protected abstract ParserStatus DetermineStatus();

        public void Prepare(ParserContext context)
        {
            if (context.Index == prepareIndex) return;

            prepareIndex = context.Index;
            PrepareChildren(ref context);
            foreach (BaseParser child in Children)
                child.Prepare(context);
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
            foreach (BaseParser child in Children)
                child.Write(context);
            Status = DetermineStatus();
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
