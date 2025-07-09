using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class StringValue : IValue
    {
        public StringValue(string value)
        {
            Value = value;
        }

        public string Value { get; }

        public override string ToString() => Value;

        public IValue this[IValue key]
        {
            get
            {
                if (key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            return new IntegerValue(Value.Length);
                    }
                }
                else if (key is IntegerValue integerKey)
                {
                    return new CharacterValue(Value[(int)integerKey.Value]);
                }
                return UndefinedValue.Instance;
            }
            set { throw new Exception(); }
        }
    }
}
