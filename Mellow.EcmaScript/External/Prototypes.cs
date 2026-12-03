using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public static class Prototypes
    {
        public static ObjectWrapper Boolean { get; } = new ObjectWrapper(NullValue.Instance, BooleanPrototype.Instance);
        public static ObjectWrapper Integer { get; } = new ObjectWrapper(NullValue.Instance, IntegerPrototype.Instance);
        public static ObjectWrapper Number { get; } = new ObjectWrapper(NullValue.Instance, NumberPrototype.Instance);
        public static ObjectWrapper Character { get; } = new ObjectWrapper(NullValue.Instance, CharacterPrototype.Instance);
        public static ObjectWrapper String { get; } = new ObjectWrapper(NullValue.Instance, StringPrototype.Instance);
        public static ObjectWrapper Object { get; } = new ObjectWrapper(NullValue.Instance, ObjectPrototype.Instance);
    }
}
