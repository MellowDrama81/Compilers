using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class UndefinedValue : IValue, IEquatable<UndefinedValue>
    {
        private UndefinedValue() { }

        public static UndefinedValue Instance { get; } = new UndefinedValue();

        public IValue this[IValue key]
        {
            get => throw NullValue.ReadError("undefined", key);
            set => throw NullValue.WriteError("undefined", key);
        }

        public bool Equals(UndefinedValue? other) => other is not null;
        public override bool Equals(object? obj) => Equals(obj as UndefinedValue);
        public override int GetHashCode() => -1;
        public override string ToString() => "undefined";
        public bool Equals(IValue? other) => Equals(other as UndefinedValue);
    }
}
