using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class OptionalReader : IReader
    {
        private bool empty;
        private readonly IReader reader;

        public OptionalReader(IReader reader)
        {
            this.reader = reader;
            empty = false;
        }

        public bool Valid => empty || reader.Valid;

        public bool Complete => empty || reader.Complete;

        public void Write(char value)
        {
            reader.Write(value);
            empty = false;
        }
    }
}
