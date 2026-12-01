using Mellow.Compilers.Parsers;
using Mellow.Compilers.Utility;

namespace Mellow.Compilers.Tests
{
    public interface ITwo<A, B> { }
    public class Same<T> : ITwo<T, T> { }

    public class UtilityTests
    {
        [Fact]
        public void FindsNonterminalImplementationsOfAType()
        {
            Assert.Equal(
                new[] { typeof(CalcNumber), typeof(CalcParentheses) }.OrderBy(type => type.Name),
                ParserHelpers.GetNonterminalImplementations(typeof(ICalcFactor)).OrderBy(type => type.Name));

            // Every level of the precedence chain includes the levels below it.
            Assert.Equal(
                new[] { typeof(CalcMultiply), typeof(CalcNumber), typeof(CalcParentheses) }.OrderBy(type => type.Name),
                ParserHelpers.GetNonterminalImplementations(typeof(ICalcTerm)).OrderBy(type => type.Name));

            // Abstract bases and interfaces aren't rules.
            Assert.DoesNotContain(typeof(IgnoringBase), ParserHelpers.GetNonterminalImplementations(typeof(IgnoringBase)));
            Assert.False(ParserHelpers.IsNonterminal(typeof(ICalcFactor)));
            Assert.True(ParserHelpers.IsNonterminal(typeof(CalcNumber)));
        }

        [Fact]
        public void FindsGenericImplementationsClosedOverTheRequestedArguments()
        {
            Assert.Contains(typeof(Wrapped<CalcNumber>), typeof(IWrapped<CalcNumber>).GetImplementations());
            Assert.Contains(typeof(Same<int>), typeof(ITwo<int, int>).GetImplementations());
            Assert.DoesNotContain(typeof(ITwo<int, string>).GetImplementations(), type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Same<>));
        }

        [Fact]
        public void GenericArgumentResolverMapsParametersToArguments()
        {
            Type wrappedInterface = typeof(Wrapped<>).GetInterfaces().Single();   // IWrapped<T>, with Wrapped's T
            Assert.True(GenericArgumentResolver.TryCreate(wrappedInterface, typeof(IWrapped<CalcNumber>), out GenericArgumentResolver? resolver));
            Assert.True(resolver!.TryResolve(typeof(Wrapped<>), out Type? resolved));
            Assert.Equal(typeof(Wrapped<CalcNumber>), resolved);

            // Different generic types don't match.
            Assert.False(GenericArgumentResolver.TryCreate(wrappedInterface, typeof(List<CalcNumber>), out _));

            // One parameter can't stand for two different arguments.
            Type sameInterface = typeof(Same<>).GetInterfaces().Single();          // ITwo<T, T>
            Assert.True(GenericArgumentResolver.TryCreate(sameInterface, typeof(ITwo<int, int>), out _));
            Assert.False(GenericArgumentResolver.TryCreate(sameInterface, typeof(ITwo<int, string>), out _));
        }

        [Fact]
        public void ExpandsInheritance()
        {
            Assert.Equal(new[] { typeof(InheritsIgnoring), typeof(IgnoringBase), typeof(object) }, typeof(InheritsIgnoring).ExpandInheritence());
            Assert.Contains(typeof(ICalcExpression), typeof(CalcAdd).Expand());
        }

        [Fact]
        public void CastsToARuntimeType()
        {
            Assert.Equal(5, Caster.Cast(typeof(int), 5));
            object strings = Caster.CastEnumerable(typeof(string), new object[] { "a", "b" });
            Assert.Equal(new[] { "a", "b" }, Assert.IsAssignableFrom<IEnumerable<string>>(strings));
        }
    }
}
