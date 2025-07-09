using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class RepeatReader : IReader
    {
        private readonly Pattern pattern;
        private IReader[] readers;

        public RepeatReader(Pattern pattern)
        {
            this.pattern = pattern;
            readers = new IReader[] { pattern.CreateReader() };
        }

        public bool Valid => readers.Any();

        public bool Complete => readers.Any(reader => reader.Complete);

        public void Write(char value)
        {
            foreach(IReader reader in readers)
                reader.Write(value);

            readers = readers.Where(reader => reader.Valid).ToArray();
            IEnumerable<IReader> nextGeneration = readers.Where(reader => reader.Valid);

            if (Complete)
                readers = nextGeneration.Append(pattern.CreateReader()).ToArray();
            else
                readers = nextGeneration.ToArray();
        }
    }
}
