using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class ListValue : IValue
    {
        private readonly List<IValue> values = new List<IValue>();

        /// <summary>The underlying elements, for built-in methods that change the list in place.</summary>
        internal List<IValue> Items => values;

        public ListValue() 
        {
            values = new List<IValue>();
        }

        public ListValue(IEnumerable<IValue> values)
        {
            this.values = values.ToList();
        }

        public IValue this[IValue key] 
        { 
            get
            {                
                if(key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            return new IntegerValue(values.Count);
                    }

                    return Builtins.ArrayMethods.Get(stringKey.Value);
                }
                else if (key is IntegerValue integerKey)
                {
                    return this[(int)integerKey.Value];
                }

                return UndefinedValue.Instance;
            }
            
            set
            {
                if (key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            LengthValue = value;
                            break;
                    }

                }
                else if (key is IntegerValue integerKey)
                {
                    this[(int)integerKey.Value] = value;
                }
            }
        }

        public IValue this[int index]
        {
            get
            {
                if (index >= 0 && index < values.Count)
                    return values[index];

                return UndefinedValue.Instance;
            }

            set
            {
                if (index < 0) throw new ArgumentOutOfRangeException("index");
                if (index >= values.Count) Length = index + 1;
                values[index] = value;
            }
        }

        public IValue LengthValue
        {
            get
            {
                return new IntegerValue(Length);
            }

            set
            {
                if (value is not IntegerValue integerValue) throw new Exception("length must be an integer");
                Length = (int)integerValue.Value;
            }
        }

        public int Length
        {
            get
            {
                return values.Count;
            }

            set
            {
                if (value < 0) throw new Exception();

                if (value < values.Count) values.RemoveRange(value, values.Count - value);
                else if (value > values.Count) values.AddRange(Enumerable.Repeat(NullValue.Instance, value - values.Count));
            }
        }

        public bool Equals(IValue? other) => other == this;

        public override string ToString() =>
            ValueFormatter.FormatContainer(this, "[", "]", "[...]", values.Select(ValueFormatter.FormatNested));
    }
}
