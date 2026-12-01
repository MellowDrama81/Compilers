using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// One place in a destructuring pattern that receives a value, with an optional default: <c>a</c>,
    /// <c>a = 1</c>, or a nested pattern such as <c>[x, y] = [0, 0]</c>. As in JavaScript, the default is evaluated,
    /// and used, only when the value is <c>undefined</c>.
    /// </summary>
    public abstract class PatternElement : ISourceNode
    {
        protected PatternElement(IResolvable? defaultValue)
        {
            Default = defaultValue;
        }

        /// <summary>The default after <c>=</c>, or <c>null</c>.</summary>
        public IResolvable? Default { get; }

        /// <summary>Stores the value, or the default if the value is <c>undefined</c>.</summary>
        public void Receive(Context context, IValue value)
        {
            if (value is UndefinedValue && Default is not null) value = Default.Resolve(context);
            Store(context, value);
        }

        protected abstract void Store(Context context, IValue value);
    }

    /// <summary>What destructuring does, shared by binding patterns (<c>var [a, b] = ...</c>) and assignment patterns (<c>[a, b] = ...</c>).</summary>
    internal static class Destructure
    {
        /// <summary>
        /// <c>[a, b, ...rest] = value</c>: the value's items (a list's elements, a string's characters, a Set's values or a
        /// Map's pairs, as for spread) in order, with <c>undefined</c> for any missing. A <c>null</c> element is a hole,
        /// which skips an item.
        /// </summary>
        public static void Array(Context context, IValue value, IReadOnlyList<PatternElement?> elements, PatternElement? rest)
        {
            IValue[] items = Spread.Items(value, ValueFormatter.FormatNested(value), "destructured").ToArray();
            for (int index = 0; index < elements.Count; index++)
                elements[index]?.Receive(context, index < items.Length ? items[index] : UndefinedValue.Instance);
            rest?.Receive(context, new ListValue(items.Skip(elements.Count)));
        }

        /// <summary>
        /// <c>{a, b: c, ...rest} = value</c>: each property's value, and for the rest, a new object with the own
        /// properties that weren't named. Any value but <c>null</c> and <c>undefined</c> can be destructured: <c>{length} = "abc"</c>.
        /// </summary>
        public static void Object(Context context, IValue value, IReadOnlyList<(IValue Key, PatternElement Element)> properties, PatternElement? rest)
        {
            if (value is NullValue or UndefinedValue)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot destructure {value}"));

            foreach ((IValue key, PatternElement element) in properties)
                element.Receive(context, value[key]);

            if (rest is null) return;
            ObjectValue remaining = new ObjectValue(UndefinedValue.Instance);
            foreach (KeyValuePair<IValue, IValue> property in Spread.Properties(value))
                if (!properties.Any(named => named.Key.Equals(property.Key)))
                    remaining[property.Key] = property.Value;
            rest.Receive(context, remaining);
        }

        public static string FormatArray(IEnumerable<PatternElement?> elements, PatternElement? rest) =>
            $"[{string.Join(", ", elements.Select(element => element?.ToString() ?? "").Concat(rest is null ? Enumerable.Empty<string>() : new[] { $"...{rest}" }))}]";

        public static string FormatObject(IEnumerable<(IValue Key, PatternElement Element)> properties, PatternElement? rest) =>
            $"{{{string.Join(", ", properties.Select(property => $"{ValueFormatter.FormatKey(property.Key)}: {property.Element}").Concat(rest is null ? Enumerable.Empty<string>() : new[] { $"...{rest}" }))}}}";
    }

    #region Binding patterns: var, parameters and catch

    /// <summary>Something a declaration, parameter or catch clause can bind: a name, or a pattern of names.</summary>
    public interface IBindingTarget : ISourceNode
    {
        /// <summary>Declares the names in the current scope, with their values taken from <paramref name="value"/>.</summary>
        void Bind(Context context, IValue value);

        /// <summary>The names it declares.</summary>
        IEnumerable<string> Names { get; }
    }

    /// <summary>An array or object binding pattern, as opposed to a plain name.</summary>
    public interface IBindingPattern : IBindingTarget
    {
    }

    /// <summary>A name in a binding pattern or parameter list.</summary>
    public class BindingName : IBindingTarget
    {
        [Nonterminal]
        public BindingName(Token<Patterns.Identifier> name) : this(name.Value) { }

        internal BindingName(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public IEnumerable<string> Names => new[] { Name };

        public void Bind(Context context, IValue value) => context.Add(Name, value);

        public override string ToString() => Name;
    }

    /// <summary>A name or pattern to bind, with an optional default: <c>a</c>, <c>a = 1</c>, <c>[x, y] = []</c>.</summary>
    public class BindingElement : PatternElement
    {
        [Nonterminal]
        public BindingElement(IBindingTarget target) : base(null)
        {
            Target = target;
        }

        [Nonterminal]
        public BindingElement(IBindingTarget target, [Literal("=")] Token equals, IResolvable defaultValue) : base(defaultValue)
        {
            Target = target;
        }

        internal BindingElement(IBindingTarget target, IResolvable? defaultValue) : base(defaultValue)
        {
            Target = target;
        }

        public IBindingTarget Target { get; }

        protected override void Store(Context context, IValue value) => Target.Bind(context, value);

        public override string ToString() => Default is null ? $"{Target}" : $"{Target} = {Default}";
    }

    /// <summary>An element of an array binding pattern followed by its comma, or a lone comma: a hole, which skips an item.</summary>
    public class ArrayBindingSlot : ISourceNode
    {
        [Nonterminal]
        public ArrayBindingSlot([Literal(",")] Token comma) { }

        [Nonterminal]
        public ArrayBindingSlot(BindingElement element, [Literal(",")] Token comma)
        {
            Element = element;
        }

        /// <summary>The element, or <c>null</c> for a hole.</summary>
        public BindingElement? Element { get; }
    }

    /// <summary><c>[a, , b = 1, ...rest]</c> in a declaration, parameter list or catch clause.</summary>
    public class ArrayBindingPattern : IBindingPattern
    {
        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, [Literal("]")] Token right)
            : this(Array.Empty<BindingElement?>(), null) { }

        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, IEnumerable<ArrayBindingSlot> slots, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element), null) { }

        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, IEnumerable<ArrayBindingSlot> slots, BindingElement last, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element).Append(last), null) { }

        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, BindingElement only, [Literal("]")] Token right)
            : this(new BindingElement?[] { only }, null) { }

        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, IEnumerable<ArrayBindingSlot> slots, [Literal("...")] Token dots, IBindingTarget rest, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element), rest) { }

        [Nonterminal]
        public ArrayBindingPattern([Literal("[")] Token left, [Literal("...")] Token dots, IBindingTarget rest, [Literal("]")] Token right)
            : this(Array.Empty<BindingElement?>(), rest) { }

        private ArrayBindingPattern(IEnumerable<BindingElement?> elements, IBindingTarget? rest)
        {
            Elements = elements.ToArray();
            Rest = rest is null ? null : new BindingElement(rest, null);
        }

        public IReadOnlyList<BindingElement?> Elements { get; }
        public BindingElement? Rest { get; }

        public IEnumerable<string> Names =>
            Elements.Append(Rest).SelectMany(element => element?.Target.Names ?? Enumerable.Empty<string>());

        public void Bind(Context context, IValue value) => Destructure.Array(context, value, Elements, Rest);

        public override string ToString() => Destructure.FormatArray(Elements, Rest);
    }

    /// <summary>
    /// A property of an object binding pattern: <c>a</c> (short for <c>a: a</c>), <c>a = 1</c>, or <c>key: target</c>
    /// where the key is a name, a string or an integer.
    /// </summary>
    public class BindingProperty : ISourceNode
    {
        [Nonterminal]
        public BindingProperty(Token<Patterns.Identifier> name)
            : this(new StringValue(name.Value), new BindingElement(new BindingName(name), null)) { }

        [Nonterminal]
        public BindingProperty(Token<Patterns.Identifier> name, [Literal("=")] Token equals, IResolvable defaultValue)
            : this(new StringValue(name.Value), new BindingElement(new BindingName(name), defaultValue)) { }

        [Nonterminal]
        public BindingProperty(Token<Patterns.Identifier> key, [Literal(":")] Token colon, BindingElement element)
            : this(new StringValue(key.Value), element) { }

        [Nonterminal]
        public BindingProperty(StringConstant key, [Literal(":")] Token colon, BindingElement element)
            : this(key.Value, element) { }

        [Nonterminal]
        public BindingProperty(IntegerConstant key, [Literal(":")] Token colon, BindingElement element)
            : this(key.Value, element) { }

        private BindingProperty(IValue key, BindingElement element)
        {
            Key = key;
            Element = element;
        }

        public IValue Key { get; }
        public BindingElement Element { get; }
    }

    /// <summary><c>{a, b: c, d = 1, ...rest}</c> in a declaration, parameter list or catch clause.</summary>
    public class ObjectBindingPattern : IBindingPattern
    {
        [Nonterminal]
        public ObjectBindingPattern([Literal("{")] Token left, [Literal("}")] Token right)
            : this(Array.Empty<BindingProperty>(), null) { }

        [Nonterminal]
        public ObjectBindingPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<BindingProperty> properties, [Literal("}")] Token right)
            : this(properties, null) { }

        [Nonterminal]
        public ObjectBindingPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<BindingProperty> properties, [Literal(",")] Token comma, [Literal("}")] Token right)
            : this(properties, null) { }

        [Nonterminal]
        public ObjectBindingPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<BindingProperty> properties, [Literal(",")] Token comma, [Literal("...")] Token dots, BindingName rest, [Literal("}")] Token right)
            : this(properties, rest) { }

        [Nonterminal]
        public ObjectBindingPattern([Literal("{")] Token left, [Literal("...")] Token dots, BindingName rest, [Literal("}")] Token right)
            : this(Array.Empty<BindingProperty>(), rest) { }

        private ObjectBindingPattern(IEnumerable<BindingProperty> properties, BindingName? rest)
        {
            Properties = properties.Select(property => (property.Key, (PatternElement)property.Element)).ToArray();
            Rest = rest is null ? null : new BindingElement(rest, null);
        }

        public IReadOnlyList<(IValue Key, PatternElement Element)> Properties { get; }
        public BindingElement? Rest { get; }

        public IEnumerable<string> Names => Properties.Select(property => (BindingElement)property.Element).Append(Rest)
            .SelectMany(element => element?.Target.Names ?? Enumerable.Empty<string>());

        public void Bind(Context context, IValue value) => Destructure.Object(context, value, Properties, Rest);

        public override string ToString() => Destructure.FormatObject(Properties, Rest);
    }

    /// <summary><c>var [a, b] = value</c> or <c>var {a, b} = value</c>: declares the pattern's names. Needs a value.</summary>
    public class DestructuringDeclaration : IAssignable
    {
        [Nonterminal]
        public DestructuringDeclaration([Keyword("var")] Token var, IBindingPattern pattern)
        {
            Pattern = pattern;
        }

        public IBindingPattern Pattern { get; }

        public void Assign(Context context, IValue value) => Pattern.Bind(context, value);

        public override string ToString() => $"var {Pattern}";
    }

    #endregion

    #region Assignment patterns: [a, b] = ...

    /// <summary>
    /// Something a destructuring assignment can assign to: a variable, <c>obj.name</c>, <c>list[i]</c>, or a nested
    /// assignment pattern.
    /// </summary>
    public interface IAssignmentTarget : IAssignable
    {
    }

    /// <summary>A target in an assignment pattern, with an optional default: <c>a</c>, <c>obj.x = 1</c>.</summary>
    public class AssignmentElement : PatternElement
    {
        [Nonterminal]
        public AssignmentElement(IAssignmentTarget target) : base(null)
        {
            Target = target;
        }

        [Nonterminal]
        public AssignmentElement(IAssignmentTarget target, [Literal("=")] Token equals, IResolvable defaultValue) : base(defaultValue)
        {
            Target = target;
        }

        internal AssignmentElement(IAssignmentTarget target, IResolvable? defaultValue) : base(defaultValue)
        {
            Target = target;
        }

        public IAssignmentTarget Target { get; }

        protected override void Store(Context context, IValue value) => Target.Assign(context, value);

        public override string ToString() => Default is null ? $"{Target}" : $"{Target} = {Default}";
    }

    /// <summary>An element of an array assignment pattern followed by its comma, or a lone comma: a hole.</summary>
    public class ArrayAssignmentSlot : ISourceNode
    {
        [Nonterminal]
        public ArrayAssignmentSlot([Literal(",")] Token comma) { }

        [Nonterminal]
        public ArrayAssignmentSlot(AssignmentElement element, [Literal(",")] Token comma)
        {
            Element = element;
        }

        public AssignmentElement? Element { get; }
    }

    /// <summary><c>[a, , obj.b = 1, ...rest] = value</c>: assigns to existing variables, properties and elements.</summary>
    public class ArrayAssignmentPattern : IAssignmentTarget
    {
        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, [Literal("]")] Token right)
            : this(Array.Empty<AssignmentElement?>(), null) { }

        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, IEnumerable<ArrayAssignmentSlot> slots, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element), null) { }

        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, IEnumerable<ArrayAssignmentSlot> slots, AssignmentElement last, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element).Append(last), null) { }

        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, AssignmentElement only, [Literal("]")] Token right)
            : this(new AssignmentElement?[] { only }, null) { }

        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, IEnumerable<ArrayAssignmentSlot> slots, [Literal("...")] Token dots, IAssignmentTarget rest, [Literal("]")] Token right)
            : this(slots.Select(slot => slot.Element), rest) { }

        [Nonterminal]
        public ArrayAssignmentPattern([Literal("[")] Token left, [Literal("...")] Token dots, IAssignmentTarget rest, [Literal("]")] Token right)
            : this(Array.Empty<AssignmentElement?>(), rest) { }

        private ArrayAssignmentPattern(IEnumerable<AssignmentElement?> elements, IAssignmentTarget? rest)
        {
            Elements = elements.ToArray();
            Rest = rest is null ? null : new AssignmentElement(rest, null);
        }

        public IReadOnlyList<AssignmentElement?> Elements { get; }
        public AssignmentElement? Rest { get; }

        public void Assign(Context context, IValue value) => Destructure.Array(context, value, Elements, Rest);

        public override string ToString() => Destructure.FormatArray(Elements, Rest);
    }

    /// <summary>A property of an object assignment pattern: <c>a</c> (short for <c>a: a</c>), <c>a = 1</c>, or <c>key: target</c>.</summary>
    public class AssignmentProperty : ISourceNode
    {
        [Nonterminal]
        public AssignmentProperty(Token<Patterns.Identifier> name)
            : this(new StringValue(name.Value), new AssignmentElement(new Variable(name), null)) { }

        [Nonterminal]
        public AssignmentProperty(Token<Patterns.Identifier> name, [Literal("=")] Token equals, IResolvable defaultValue)
            : this(new StringValue(name.Value), new AssignmentElement(new Variable(name), defaultValue)) { }

        [Nonterminal]
        public AssignmentProperty(Token<Patterns.Identifier> key, [Literal(":")] Token colon, AssignmentElement element)
            : this(new StringValue(key.Value), element) { }

        [Nonterminal]
        public AssignmentProperty(StringConstant key, [Literal(":")] Token colon, AssignmentElement element)
            : this(key.Value, element) { }

        [Nonterminal]
        public AssignmentProperty(IntegerConstant key, [Literal(":")] Token colon, AssignmentElement element)
            : this(key.Value, element) { }

        private AssignmentProperty(IValue key, AssignmentElement element)
        {
            Key = key;
            Element = element;
        }

        public IValue Key { get; }
        public AssignmentElement Element { get; }
    }

    /// <summary><c>{a, b: obj.c, d = 1, ...rest} = value</c>: assigns to existing variables, properties and elements.</summary>
    public class ObjectAssignmentPattern : IAssignmentTarget
    {
        [Nonterminal]
        public ObjectAssignmentPattern([Literal("{")] Token left, [Literal("}")] Token right)
            : this(Array.Empty<AssignmentProperty>(), null) { }

        [Nonterminal]
        public ObjectAssignmentPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<AssignmentProperty> properties, [Literal("}")] Token right)
            : this(properties, null) { }

        [Nonterminal]
        public ObjectAssignmentPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<AssignmentProperty> properties, [Literal(",")] Token comma, [Literal("}")] Token right)
            : this(properties, null) { }

        [Nonterminal]
        public ObjectAssignmentPattern([Literal("{")] Token left, [Separator(",")] IEnumerable<AssignmentProperty> properties, [Literal(",")] Token comma, [Literal("...")] Token dots, IAssignmentTarget rest, [Literal("}")] Token right)
            : this(properties, rest) { }

        [Nonterminal]
        public ObjectAssignmentPattern([Literal("{")] Token left, [Literal("...")] Token dots, IAssignmentTarget rest, [Literal("}")] Token right)
            : this(Array.Empty<AssignmentProperty>(), rest) { }

        private ObjectAssignmentPattern(IEnumerable<AssignmentProperty> properties, IAssignmentTarget? rest)
        {
            Properties = properties.Select(property => (property.Key, (PatternElement)property.Element)).ToArray();
            Rest = rest is null ? null : new AssignmentElement(rest, null);
        }

        public IReadOnlyList<(IValue Key, PatternElement Element)> Properties { get; }
        public AssignmentElement? Rest { get; }

        public void Assign(Context context, IValue value) => Destructure.Object(context, value, Properties, Rest);

        public override string ToString() => Destructure.FormatObject(Properties, Rest);
    }

    #endregion
}
