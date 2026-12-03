namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A read-only collection of built-in functions and constants, such as <c>Math</c>. Scripts can read its members
    /// (<c>Math.PI</c>, <c>Math.max(1, 2)</c>) but not change them, since it's shared by every script.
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

        public IValue this[IValue key]
        {
            get => key is StringValue name && members.TryGetValue(name.Value, out IValue? member) ? member : UndefinedValue.Instance;
            set => throw new Exception($"{Name} is read-only");
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"[{Name}]";
    }
}
