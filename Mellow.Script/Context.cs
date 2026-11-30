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
                
                // Built-ins (Math, Object, parseInt...) are found last, so a script's own variables shadow them.
                if (Parent is null) return Builtins.Globals.Get(key);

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
                    if (Builtins.Globals.Get(key) is not UndefinedValue)
                        throw new Exception($"{key} is built in and can't be assigned; declare it with var to shadow it");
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

        /// <summary>Set by <c>break</c> or <c>continue</c>. Blocks pass it outwards until a loop (or label) consumes it.</summary>
        public Jump Jump { get; private set; }

        /// <summary>The label of a pending <c>break label</c> or <c>continue label</c>; null for an unlabelled jump.</summary>
        public string? JumpLabel { get; private set; }

        /// <summary>True when the rest of the current block should be skipped: after a <c>return</c>, <c>break</c> or <c>continue</c>.</summary>
        public bool Interrupted => Return is not null || Jump != Jump.None;

        public void SetJump(Jump jump, string? label = null)
        {
            Jump = jump;
            JumpLabel = jump == Jump.None ? null : label;
        }

        public void ClearJump() => SetJump(Jump.None);

        /// <summary>Copies a pending <c>return</c>, <c>break</c> or <c>continue</c> from an inner scope to this one.</summary>
        public void TakeInterruption(Context inner)
        {
            if (inner.Return is not null) Return = inner.Return;
            if (inner.Jump != Jump.None) SetJump(inner.Jump, inner.JumpLabel);
        }

        /// <summary>The error for a pending jump that nothing consumed, e.g. <c>'break' outside a loop</c>.</summary>
        public string UnhandledJumpMessage()
        {
            string keyword = Jump.ToString().ToLowerInvariant();
            return JumpLabel is null
                ? $"'{keyword}' outside a loop"
                : $"'{keyword} {JumpLabel}' doesn't match an enclosing label";
        }
    }
}
