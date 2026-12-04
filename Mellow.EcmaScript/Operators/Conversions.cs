using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators
{
    /// <summary>Which kind of value an object is being converted for (see <see cref="Conversions.ToPrimitive"/>).</summary>
    public enum PrimitiveHint
    {
        /// <summary>For <c>+</c> and <c>==</c>, which take either: <c>valueOf</c> is tried first (text first for a date).</summary>
        Default,
        /// <summary>For arithmetic and comparison: <c>valueOf</c> first.</summary>
        Number,
        /// <summary>For text: templates, <c>String(x)</c>, property keys. <c>toString</c> first.</summary>
        String,
    }

    /// <summary>Turning objects into primitives, as JavaScript's ToPrimitive does.</summary>
    public static class Conversions
    {
        internal static IValue ToObject(IValue value, IValue? customPrototype = null)
        {
            if (PropertyAccess.IsObject(value)) return value;
            if (Operations.IsNullish(value))
                throw new ScriptException(new ErrorValue("TypeError", "Cannot convert null or undefined to object"));
            if (value is CharacterValue character) value = new StringValue(character.Value.ToString());
            IValue prototype = customPrototype ?? (value switch
            {
                StringValue => Realm.Current.StringPrototype,
                BooleanValue => Realm.Current.BooleanPrototype,
                IntegerValue or NumberValue => Realm.Current.NumberPrototype,
                SymbolValue => Realm.Current.SymbolPrototype,
                BigIntValue => Realm.Current.BigIntPrototype,
                _ => Realm.Current.ObjectPrototype,
            });
            PrimitiveObject result = new(prototype, value);
            if (value is StringValue text)
            {
                result.DefineDataProperty(new StringValue("length"), new IntegerValue(text.Value.Length), false, false, false);
                for (int index = 0; index < text.Value.Length; index++)
                {
                    StringValue key = new(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    result.DefineDataProperty(key, new StringValue(text.Value[index].ToString()), false, true, false);
                }
            }
            return result;
        }

        /// <summary>
        /// A primitive for <paramref name="value"/>: the value itself if it's already one; otherwise what the object's
        /// <c>[Symbol.toPrimitive](hint)</c> method gives, or else its <c>valueOf()</c> or <c>toString()</c>, whichever
        /// comes first for the hint and gives a primitive. So <c>[1, 2] + ""</c> is <c>"1,2"</c>, <c>{} + ""</c> is
        /// <c>"[object Object]"</c>, and an object with <c>valueOf() { return 42 }</c> works in arithmetic. If none gives a
        /// primitive, it's a <c>TypeError</c>.
        /// </summary>
        public static IValue ToPrimitive(IValue value, PrimitiveHint hint)
        {
            if (!PropertyAccess.IsObject(value)) return value;

            switch (value)
            {
                // A date is text, except for arithmetic, as in JavaScript.
                case DateValue date when !Realm.Current.IsStandards:
                    return hint == PrimitiveHint.Number ? date.TimeValue : new StringValue(date.ToString());
                case RegexValue regex when !Realm.Current.IsStandards:
                    return new StringValue(regex.ToString());
                case External.ObjectWrapper wrapper:
                    return new StringValue(wrapper.Instance.ToString() ?? "");
            }

            IValue exoticMethod = value[SymbolValue.ToPrimitive];
            if (!Operations.IsNullish(exoticMethod))
            {
                if (exoticMethod is not IFunction exotic)
                    throw new ScriptException(new ErrorValue("TypeError", "Symbol.toPrimitive must be callable"));
                IValue result = exotic.Call(value, new IValue[] { new StringValue(hint.ToString().ToLowerInvariant()) });
                return PropertyAccess.IsObject(result)
                    ? throw new ScriptException(new ErrorValue("TypeError", "Cannot convert object to primitive value"))
                    : result;
            }

            return OrdinaryToPrimitive(value, hint);
        }

        internal static IValue OrdinaryToPrimitive(IValue value, PrimitiveHint hint)
        {
            foreach (string name in hint == PrimitiveHint.String ? new[] { "toString", "valueOf" } : new[] { "valueOf", "toString" })
            {
                if (Method(value, name) is not IFunction method) continue;
                IValue result = method.Call(value, Array.Empty<IValue>());
                if (!PropertyAccess.IsObject(result)) return result;
            }

            throw new ScriptException(new ErrorValue("TypeError", "Cannot convert object to primitive value"));
        }

        /// <summary>
        /// The value's method called <paramref name="name"/>, or <c>Object.prototype</c>'s for values (Maps, errors,
        /// promises and so on) that don't inherit from it themselves.
        /// </summary>
        private static IValue Method(IValue value, string name)
        {
            IValue method = value[new StringValue(name)];
            return method is IFunction || Realm.Current.IsStandards && (ObjectOperations.Store(value) is not null ||
                value is ProxyValue or ModuleNamespaceValue { IsStandard: true } or ListValue { IsExotic: true })
                ? method : Realm.Current.ObjectPrototype.Get(new StringValue(name), value);
        }
    }
}
