using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Mellow.Script.Utility;

namespace Mellow.Script.External
{
    public class ObjectWrapper : BaseValue, IEquatable<ObjectWrapper>
    {
        Dictionary<string, PropertyInfo> properties = new Dictionary<string, PropertyInfo>();
        Dictionary<string, MethodWrapper> methods = new Dictionary<string, MethodWrapper>();

        public ObjectWrapper(IValue prototype, object instance) : base(prototype)
        {
            Type = typeof(object);
            Instance = instance;

            properties = Type.GetProperties().ToDictionary(property => property.Name);
            methods = Type.GetMethods().GroupBy(method => method.Name).ToDictionary(group => group.Key, group => new MethodWrapper(group));
        }
        public ObjectWrapper(object instance) : base(Prototypes.Object)
        {
            Type = typeof(object);
            Instance = instance;

            properties = Type.GetProperties().ToDictionary(property => property.Name);
            methods = Type.GetMethods().GroupBy(method => method.Name).ToDictionary(group => group.Key, group => new MethodWrapper(group));
        }

        public Type Type { get; }
        public object Instance { get; }

        public override IValue Get(string key)
        {
            if (properties.TryGetValue(key, out PropertyInfo? property)) return ValueWrapper.Wrap(property.GetValue(Instance));
            if (methods.TryGetValue(key, out MethodWrapper? methodWrapper)) return methodWrapper;
            return UndefinedValue.Instance;
        }

        public override void Set(string key, IValue value)
        {
            if (!properties.TryGetValue(key, out PropertyInfo? property))
                throw new Exception();

            if (!property.CanWrite) throw new Exception("Read Only");

            object? unwrapped = ValueWrapper.Unwrap(value);

            if (unwrapped is null)
            {
                if (!property.AcceptsNull())
                    throw new Exception();
            }
            else
            {
                Type valueType = property.PropertyType;
                if (!property.PropertyType.IsAssignableFrom(valueType)) throw new Exception();
            }

            property.SetValue(Instance, unwrapped);
        }


        public bool Equals(ObjectWrapper? other) => other is not null && Instance.Equals(other.Instance);
        public override bool Equals(IValue? other) => Equals(other as ObjectWrapper);
        public override int HashCode => Instance.GetHashCode();

        
    }
}
