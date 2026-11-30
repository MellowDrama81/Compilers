using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class ObjectValue : IValue
    {
        public ObjectValue(IValue prototype)
        {
            Prototype = prototype;
        }

        // Ordered, so Object.keys and printing list properties in the order they were added, as in JavaScript.
        private readonly OrderedDictionary<IValue, IValue> properties = new OrderedDictionary<IValue, IValue>();

        /// <summary>The object's own properties (not its prototype's), in the order they were added.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties => properties;

        internal bool HasOwn(IValue key) => properties.ContainsKey(key);

        public IValue Prototype { get; }

        public IValue this[IValue key] 
        { 
            get
            {
                if (key is UndefinedValue) throw new Exception();
                if (properties.TryGetValue(key, out var value)) return value;
                if (Prototype is UndefinedValue) return UndefinedValue.Instance;
                return Prototype[key];
            } 
            
            set 
            {
                if (key is UndefinedValue) throw new Exception();
                if (value is UndefinedValue)
                {
                    properties.Remove(key);
                }
                else
                {
                    properties[key] = value;
                }
            }
        }

        public bool Equals(IValue? other) => other == this;

        public override string ToString() =>
            ValueFormatter.FormatContainer(this, "{", "}", "{...}",
                properties.Select(property => $"{ValueFormatter.FormatKey(property.Key)}: {ValueFormatter.FormatNested(property.Value)}"));
    }
}
