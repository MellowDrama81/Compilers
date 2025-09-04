using Mellow.Compilers.Patterns;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class Multiple<Item, Separator> : Multiple<Item>
    {
        private readonly Separator[] separators;

        public Multiple(IEnumerable<Item> items, IEnumerable<Separator> separators)
            : base(items)
        {
            this.separators = separators.ToArray();
        }
    }

    public class Multiple<Item> : IEnumerable<Item>
    {
        private readonly Item[] items;

        public Multiple(IEnumerable<Item> items)
        { 
            this.items = items.ToArray();
        }

        public IEnumerator<Item> GetEnumerator() => items.AsEnumerable().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();
    }
}
