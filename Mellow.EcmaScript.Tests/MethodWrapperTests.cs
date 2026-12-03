using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    public class MethodWrapperTests
    {
        private class Sample
        {
            public string Overload(int value) => "int";
            public string Overload(long value) => "long";
            public string Overload(double value) => "double";
            public string Overload(string value) => "string";
            public string Overload(object value) => "object";

            public long Add(long a, long b = 10) => a + b;

            public string Greet(string? name) => name is null ? "nobody" : $"hi {name}";

            public void DoNothing() { }

            public static long StaticSquare(long value) => value * value;

            public void Throws() => throw new InvalidOperationException("boom");
        }

        private class Derived : Sample { }

        private static MethodWrapper Wrap(string name) =>
            new MethodWrapper(typeof(Sample).GetMethods().Where(method => method.Name == name));

        private static readonly ObjectWrapper instance = new ObjectWrapper(new Sample());

        [Fact]
        public void PicksMostSpecificOverload()
        {
            MethodWrapper overload = Wrap(nameof(Sample.Overload));
            Assert.Equal(new StringValue("long"), overload.Call(instance, [new IntegerValue(1)]));
            Assert.Equal(new StringValue("double"), overload.Call(instance, [new NumberValue(1.5)]));
            Assert.Equal(new StringValue("string"), overload.Call(instance, [new StringValue("x")]));
            Assert.Equal(new StringValue("object"), overload.Call(instance, [BooleanValue.True]));
        }

        [Fact]
        public void FillsOptionalParameters()
        {
            MethodWrapper add = Wrap(nameof(Sample.Add));
            Assert.Equal(new IntegerValue(11), add.Call(instance, [new IntegerValue(1)]));
            Assert.Equal(new IntegerValue(3), add.Call(instance, [new IntegerValue(1), new IntegerValue(2)]));
        }

        [Fact]
        public void PassesNullToNullableParameter()
        {
            MethodWrapper greet = Wrap(nameof(Sample.Greet));
            Assert.Equal(new StringValue("nobody"), greet.Call(instance, [NullValue.Instance]));
            Assert.Equal(new StringValue("hi bob"), greet.Call(instance, [new StringValue("bob")]));
        }

        [Fact]
        public void VoidReturnsUndefined()
        {
            Assert.Same(UndefinedValue.Instance, Wrap(nameof(Sample.DoNothing)).Call(instance, []));
        }

        [Fact]
        public void CallsStaticMethodWithoutInstance()
        {
            Assert.Equal(new IntegerValue(9), Wrap(nameof(Sample.StaticSquare)).Call(UndefinedValue.Instance, [new IntegerValue(3)]));
        }

        [Fact]
        public void AcceptsDerivedInstance()
        {
            Assert.Equal(new IntegerValue(3), Wrap(nameof(Sample.Add)).Call(new ObjectWrapper(new Derived()), [new IntegerValue(1), new IntegerValue(2)]));
        }

        [Fact]
        public void RejectsBadCalls()
        {
            MethodWrapper add = Wrap(nameof(Sample.Add));
            Assert.ThrowsAny<Exception>(() => add.Call(instance, []));
            Assert.ThrowsAny<Exception>(() => add.Call(instance, [new IntegerValue(1), new IntegerValue(2), new IntegerValue(3)]));
            Assert.ThrowsAny<Exception>(() => add.Call(instance, [new StringValue("x")]));
            Assert.ThrowsAny<Exception>(() => add.Call(UndefinedValue.Instance, [new IntegerValue(1)]));
        }

        [Fact]
        public void PropagatesInnerException()
        {
            Assert.Throws<InvalidOperationException>(() => Wrap(nameof(Sample.Throws)).Call(instance, []));
        }
    }
}
