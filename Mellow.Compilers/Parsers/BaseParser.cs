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
        public readonly Guid ID = Guid.NewGuid();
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

        public abstract object Read();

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
