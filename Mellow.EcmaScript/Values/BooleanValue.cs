using Mellow.EcmaScript.External;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class BooleanValue : BaseValue, IEquatable<BooleanValue>
    {
        private BooleanValue(bool value) : base(Prototypes.Boolean)
        {
            Value = value;
        }

        public bool Value { get; }

        public static BooleanValue True { get; } = new BooleanValue(true);
        public static BooleanValue False { get; } = new BooleanValue(false);

        public static BooleanValue From(bool value) => value ? True : False;

        /// <summary>The methods are on <c>Boolean.prototype</c> (see <see cref="Realm"/>).</summary>
        public override IValue Get(string key)
        {
            IValue method = Realm.Current.BooleanPrototype.Get(new StringValue(key), this);
            return method is UndefinedValue ? base.Get(key) : method;
        }

        public bool Equals(BooleanValue? other) => other is not null && other.Value == this.Value;
        public override int HashCode => Value.GetHashCode();
        public override string ToString() => Value ? "true" : "false";
        public override bool Equals(IValue? other) => Equals(other as BooleanValue);
    }
}
