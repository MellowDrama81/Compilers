using Mellow.EcmaScript.Values;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Mellow.EcmaScript.Utility;

namespace Mellow.EcmaScript.External
{
    public class ObjectWrapper : BaseValue, IEquatable<ObjectWrapper>
    {
        private sealed record TypeMembers(
            IReadOnlyDictionary<string, PropertyInfo> Properties,
            IReadOnlyDictionary<string, MethodWrapper> Methods);

        // Reflecting a type is expensive and every wrapped object needs it, so share it per type.
        private static readonly ConcurrentDictionary<Type, TypeMembers> membersCache = new ConcurrentDictionary<Type, TypeMembers>();

        private readonly TypeMembers members;

        public ObjectWrapper(IValue prototype, object instance) : base(prototype)
        {
            Instance = instance;
            Type = instance.GetType();
            members = membersCache.GetOrAdd(Type, ReflectMembers);
        }

        public ObjectWrapper(object instance) : this(Prototypes.Object, instance)
        {
        }

        public Type Type { get; }
        public object Instance { get; }

        private static TypeMembers ReflectMembers(Type type)
        {
            InheritenceComparer comparer = new InheritenceComparer();

            // Skip indexers, and where a property is hidden with 'new' keep the most derived one.
            Dictionary<string, PropertyInfo> properties = type.GetProperties()
                .Where(property => property.GetIndexParameters().Length == 0)
                .GroupBy(property => property.Name)
                .ToDictionary(group => group.Key, group => group.OrderByDescending(property => property.DeclaringType, comparer).First());

            // Skip property/event accessors and operators (get_X, set_X, op_Addition...).
            Dictionary<string, MethodWrapper> methods = type.GetMethods()
                .Where(method => !method.IsSpecialName)
                .GroupBy(method => method.Name)
                .ToDictionary(group => group.Key, group => new MethodWrapper(group));

            return new TypeMembers(properties, methods);
        }

        public override IValue Get(string key)
        {
            if (members.Properties.TryGetValue(key, out PropertyInfo? property))
            {
                if (!property.CanRead || property.GetMethod?.IsPublic != true) throw new Exception($"Property '{key}' is write only");
                return ValueWrapper.Wrap(property.GetValue(Instance));
            }
            if (members.Methods.TryGetValue(key, out MethodWrapper? methodWrapper)) return methodWrapper;
            return UndefinedValue.Instance;
        }

        public override void Set(string key, IValue value)
        {
            if (!members.Properties.TryGetValue(key, out PropertyInfo? property))
                throw new Exception($"'{Type.Name}' has no property '{key}'");

            if (!property.CanWrite || property.SetMethod?.IsPublic != true) throw new Exception($"Property '{key}' is read only");

            object? unwrapped = ValueWrapper.Unwrap(value);
            Type targetType = property.PropertyType.NotNullable();

            if (unwrapped is null)
            {
                if (!property.AcceptsNull())
                    throw new Exception($"Property '{key}' does not accept null");
            }
            else
            {
                // Script integers are longs and numbers are doubles; narrow/widen them to the property's numeric type.
                if (unwrapped is long or double && targetType.IsPrimitive && targetType != typeof(bool) && targetType != typeof(char))
                    unwrapped = Convert.ChangeType(unwrapped, targetType);

                if (!targetType.IsInstanceOfType(unwrapped))
                    throw new Exception($"Property '{key}' of type '{property.PropertyType.Name}' cannot be set to a value of type '{unwrapped.GetType().Name}'");
            }

            property.SetValue(Instance, unwrapped);
        }


        public bool Equals(ObjectWrapper? other) => other is not null && Instance.Equals(other.Instance);
        public override bool Equals(IValue? other) => Equals(other as ObjectWrapper);
        public override int HashCode => Instance.GetHashCode();


    }
}
