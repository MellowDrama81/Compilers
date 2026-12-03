using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class NullValue : IValue, IEquatable<NullValue>
    {
        private NullValue() { }

        public static NullValue Instance { get; } = new NullValue();

        public IValue this[IValue key]
        {
            get => throw ReadError("null", key);
            set => throw WriteError("null", key);
        }

        // As JavaScript words them. Optional chaining (a?.b) avoids them.
        internal static ScriptException ReadError(string name, IValue key) =>
            new ScriptException(new ErrorValue("TypeError", $"Cannot read properties of {name} (reading '{key}')"));

        internal static ScriptException WriteError(string name, IValue key) =>
            new ScriptException(new ErrorValue("TypeError", $"Cannot set properties of {name} (setting '{key}')"));

        public bool Equals(NullValue? other) => other is not null;
        public override bool Equals(object? obj) => Equals(obj as NullValue);
        public override int GetHashCode() => 0;
        public override string ToString() => "null";

        public bool Equals(IValue? other) => Equals(other as NullValue);
    }
}
