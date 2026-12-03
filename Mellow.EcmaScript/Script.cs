using Mellow.Compilers;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A whole program, as <see cref="Interpreter.Parse"/> reads it: statements one after another, as in a JavaScript
    /// file, with no braces needed around them. A program that's a single <c>{ ... }</c> block is that block, as before.
    /// </summary>
    public class Script : ISourceNode
    {
        [Nonterminal]
        public Script(IEnumerable<IBlock> statements)
        {
            Statements = statements.ToArray();
        }

        [Nonterminal]
        public Script(IEnumerable<IBlock> statements, FinalStatement last)
        {
            Statements = statements.Append(last.Statement).ToArray();
        }

        [Nonterminal]
        public Script(FinalStatement last)
        {
            Statements = new IBlock[] { last.Statement };
        }

        public IReadOnlyList<IBlock> Statements { get; }

        /// <summary>The program as a block, which is what runs it (see <see cref="Block.Run"/>).</summary>
        public Block ToBlock() => Statements is [Block block] ? block : new Block(Statements);
    }
}
