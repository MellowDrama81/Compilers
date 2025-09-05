using Mellow.Script.Values;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Context
    {
        private readonly Dictionary<string, IValue> variables = new Dictionary<string, IValue>();

        public Context(Context? parent = null, IValue? thisValue = null)
        {
            Parent = parent;
            ThisValue = thisValue ?? UndefinedValue.Instance;
        }

        public Context? Parent { get; }
        public IValue ThisValue { get; }

        public IValue this[string key] 
        { 
            get
            {
                if (key == "this" && ThisValue is not UndefinedValue) return ThisValue;

                if(variables.TryGetValue(key, out IValue? value)) return value;
                
                if (ThisValue is not UndefinedValue)
                {
                    value = ThisValue[new StringValue(key)];
                    if(value is not UndefinedValue) return value;
                }
                
                if (Parent is null) return UndefinedValue.Instance;
                
                return Parent[key];
            } 

            set
            {
                if (variables.ContainsKey(key))
                {
                    variables[key] = value;
                }
                else if (Parent is null)
                {
                    throw new Exception($"{key} does not exist");
                }
                else
                {
                    Parent[key] = value;
                }
            }
        }

        public ICollection<string> Keys => variables.Keys;

        public void Add(string key, IValue value)
        {
            if (variables.ContainsKey(key)) throw new Exception($"{key} already declared");
            variables.Add(key, value);
        }
                
        public bool Remove(string key) => variables.Remove(key);

        public IValue? Return { get; set; }
    }
}
