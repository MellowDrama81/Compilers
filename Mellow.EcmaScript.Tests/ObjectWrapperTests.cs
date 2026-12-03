using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    public class ObjectWrapperTests
    {
        private class Base
        {
            public object Hidden => "base";
        }

        private class Person : Base
        {
            public string? Name { get; set; }
            public int Age { get; set; }
            public double Height { get; set; }
            public string Id { get; private set; } = "fixed";
            public new string Hidden => "derived";

            // Overloaded indexers share the property name "Item".
            public string this[int index] => "int";
            public string this[string key] => "string";

            public string Describe() => $"{Name} ({Age})";
        }

        [Fact]
        public void ReflectsInstanceType()
        {
            ObjectWrapper wrapper = new ObjectWrapper(new Person());
            Assert.Equal(typeof(Person), wrapper.Type);
        }

        [Fact]
        public void GetsAndSetsProperties()
        {
            Person person = new Person();
            ObjectWrapper wrapper = new ObjectWrapper(person);

            wrapper.Set("Name", new StringValue("Ann"));
            wrapper.Set("Age", new IntegerValue(42));
            wrapper.Set("Height", new IntegerValue(2));

            Assert.Equal("Ann", person.Name);
            Assert.Equal(42, person.Age);
            Assert.Equal(2.0, person.Height);
            Assert.Equal(new StringValue("Ann"), wrapper.Get("Name"));
            Assert.Equal(new IntegerValue(42), wrapper.Get("Age"));

            wrapper.Set("Name", NullValue.Instance);
            Assert.Null(person.Name);
        }

        [Fact]
        public void RejectsInvalidSets()
        {
            ObjectWrapper wrapper = new ObjectWrapper(new Person());
            Assert.ThrowsAny<Exception>(() => wrapper.Set("Age", new StringValue("old")));
            Assert.ThrowsAny<Exception>(() => wrapper.Set("Age", NullValue.Instance));
            Assert.ThrowsAny<Exception>(() => wrapper.Set("Id", new StringValue("x")));
            Assert.ThrowsAny<Exception>(() => wrapper.Set("Missing", new IntegerValue(1)));
        }

        [Fact]
        public void UsesMostDerivedHiddenProperty()
        {
            Assert.Equal(new StringValue("derived"), new ObjectWrapper(new Person()).Get("Hidden"));
        }

        [Fact]
        public void ExposesCallableMethods()
        {
            ObjectWrapper wrapper = new ObjectWrapper(new Person { Name = "Bo", Age = 7 });

            IValue describe = wrapper.Get("Describe");
            Assert.IsType<MethodWrapper>(describe);
            Assert.Equal(new StringValue("Bo (7)"), ((MethodWrapper)describe).Call(wrapper, []));

            Assert.Same(UndefinedValue.Instance, wrapper.Get("get_Name"));
            Assert.Same(UndefinedValue.Instance, wrapper.Get("Missing"));
        }
    }
}
