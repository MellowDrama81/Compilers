using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class AnyReader : IReader
    {
        IReader[] readers;

        public AnyReader(IEnumerable<IReader> readers) 
        {
            this.readers = readers.Where(r=>r.Valid).ToArray();
        }

        public bool Valid => readers.Any();

        public bool Complete => readers.Any(r=>r.Complete);

        public void Write(char value)
        {
            foreach(IReader reader in readers)
                reader.Write(value);

            readers = readers.Where((r)=>r.Complete).ToArray();
        }
    }
}
