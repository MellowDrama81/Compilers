using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public abstract class BaseValue : IValue
    {
        public BaseValue(IValue? prototype)
        {
            Prototype = prototype ?? UndefinedValue.Instance;
        }

        public IValue this[IValue key] { 
            get 
            {
                IValue value = Get(key);
                if(value is not UndefinedValue) return value;
                if(Prototype is not UndefinedValue && Prototype is not NullValue) return Prototype[key];
                return UndefinedValue.Instance;
            }
            set
            {
                Set(key, value);
            }
        }

        public virtual IValue Get(IValue key)
        {
            if(key is StringValue stringValue) return Get(stringValue.Value);
            if (key is IntegerValue integerValue) return Get(integerValue.Value);
            return UndefinedValue.Instance;
        }

        public virtual void Set(IValue key, IValue value)
        {
            if (key is StringValue stringValue) 
            { 
                Set(stringValue.Value, value);
                return;
            }

            if (key is IntegerValue integerValue)
            {
                Set(integerValue.Value, value);
                return;
            }

            throw new Exception($"Can't set a property named {key} on {GetType().Name}");
        }

        public virtual IValue Get(string key) => UndefinedValue.Instance;
        public virtual void Set(string key, IValue value) => throw new Exception($"Can't set property '{key}' on {GetType().Name}");
        public virtual IValue Get(long key) => UndefinedValue.Instance;
        public virtual void Set(long key, IValue value) => throw new Exception($"Can't set index {key} on {GetType().Name}");

        public IValue Prototype { get; }

        public abstract bool Equals(IValue? other);
        public abstract int HashCode { get; }
        public override bool Equals(object? obj) => Equals(obj as BaseValue);
        public override int GetHashCode() => HashCode;
    }
}
