using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class Tokeniser
    {
        public static void For(Type type)
        {
            HashSet<string> terminals = new HashSet<string>(); 

            TypeQueue queue = new TypeQueue();
            queue.Enqueue(type);
            
            while (queue.HasMore)
            {
                Type current = queue.Dequeue();

                foreach (ConstructorInfo constructor in GetNonterminalConstructors(current))
                {
                    foreach(ParameterInfo parameter in constructor.GetParameters())
                    {
                        LiteralAttribute[] terminalAttributes = parameter.GetCustomAttributes<LiteralAttribute>().ToArray();

                        if(terminalAttributes.Length == 0)
                        {
                            queue.Enqueue(parameter.ParameterType);
                        }
                        else
                        {
                            terminals.UnionWith(terminalAttributes.SelectMany(attribute => attribute.Values));
                        }
                    }
                }
            }
        }

        private static IEnumerable<ConstructorInfo> GetNonterminalConstructors(Type type)
            => type.GetConstructors().Where(constructor => constructor.GetCustomAttribute<NonterminalAttribute>() is not null);

        private class TypeQueue
        {
            private readonly Queue<Type> queue = new Queue<Type>();
            private readonly HashSet<Type> seen = new HashSet<Type>();

            public void Enqueue(Type type)
            {
                if (seen.Contains(type)) return;

                queue.Enqueue(type);
                seen.Add(type);
            }

            public Type Dequeue() => queue.Dequeue();

            public bool HasMore => queue.Count > 0;
        }
    }
}
