namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A collection of built-in functions and constants, such as <c>Math</c>. The compatibility API exposes
    /// shared read-only members. The standards runtime supplies a property store per realm.
    /// </summary>
    public class NamespaceValue : IValue
    {
        private readonly IReadOnlyDictionary<string, IValue> members;

        public NamespaceValue(string name, IEnumerable<KeyValuePair<string, IValue>> members)
        {
            Name = name;
            this.members = members.ToDictionary(member => member.Key, member => member.Value);
        }

        public string Name { get; }

        public IEnumerable<string> MemberNames => members.Keys;

        internal ObjectValue CreateProperties(Realm realm)
        {
            ObjectValue result = new(realm.ObjectPrototype);
            foreach ((string name, IValue value) in members)
                result.DefineDataProperty(new StringValue(name),
                    value.GetType() == typeof(NativeFunction) ? ((NativeFunction)value).InRealm(realm) : value, writable: value is IFunction,
                    enumerable: false, configurable: value is IFunction);
            result.DefineDataProperty(SymbolValue.ToStringTag, new StringValue(Name), false, false, true);
            return result;
        }

        public IValue this[IValue key]
        {
            get => Realm.Current.IsStandards ? Realm.Current.NamespaceProperties(this).Get(key, this)
                : key is StringValue name && members.TryGetValue(name.Value, out IValue? member) ? member : UndefinedValue.Instance;
            set
            {
                if (!Realm.Current.IsStandards) throw new Exception($"{Name} is read-only");
                if (!Realm.Current.NamespaceProperties(this).TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot assign property '{key}'"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"[{Name}]";
    }
}
