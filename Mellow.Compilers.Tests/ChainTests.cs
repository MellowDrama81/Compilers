using Mellow.Compilers.Chains;

namespace Mellow.Compilers.Tests
{
    public class ChainTests
    {
        [Fact]
        public void EmptyChainIsEmpty() => Assert.Empty(EmptyChain<int>.Instance);

        [Fact]
        public void PrefixChainListsValuesInOrder()
        {
            IChain<int> chain = new PrefixChain<int>(new PrefixChain<int>(new PrefixChain<int>(EmptyChain<int>.Instance, 1), 2), 3);
            Assert.Equal(new[] { 1, 2, 3 }, chain);
        }

        // Parse paths share their prefixes, so extending a chain must never change another chain built from the same prefix.
        [Fact]
        public void ChainsShareAPrefixWithoutAffectingEachOther()
        {
            IChain<string> prefix = new PrefixChain<string>(EmptyChain<string>.Instance, "a");
            IChain<string> left = new PrefixChain<string>(prefix, "b");
            IChain<string> right = new PrefixChain<string>(prefix, "c");

            Assert.Equal(new[] { "a" }, prefix);
            Assert.Equal(new[] { "a", "b" }, left);
            Assert.Equal(new[] { "a", "c" }, right);
        }
    }
}
