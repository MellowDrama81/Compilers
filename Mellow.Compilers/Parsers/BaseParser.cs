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
