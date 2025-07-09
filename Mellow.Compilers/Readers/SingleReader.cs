using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public abstract class SingleReader : IReader
    {
        protected abstract bool Check(char value);

        public bool Valid { get; protected set; }
        public bool Complete { get; protected set; }

        public void Write(char value)
        {
            if (Valid && !Complete && Check(value))
            {
                Complete = true;
            }
            else
            {
                Valid = false;
                Complete = false;
            }
        }
    }
}
