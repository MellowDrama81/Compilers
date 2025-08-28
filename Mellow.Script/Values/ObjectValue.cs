using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class ObjectValue : IValue
    {
        public ObjectValue(IValue parent)
        {
            Parent = parent;
        }

        private readonly Dictionary<IValue, IValue> properties = new Dictionary<IValue, IValue>();

        public IValue Parent { get; }

        public IValue this[IValue key] 
        { 
            get
            {
                if (key is UndefinedValue) throw new Exception();
                if (properties.TryGetValue(key, out var value)) return value;
                if (Parent is UndefinedValue) return UndefinedValue.Instance;
                return Parent[key];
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
    }
}
