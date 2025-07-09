using Mellow.Compilers.Chains;
using Mellow.Compilers.Matchers;
using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class SequenceReader : IReader
    {
        private readonly Pattern[] patterns;

        private IIndexedReader[] readers;

        public SequenceReader(IEnumerable<Pattern> patterns) 
        {
            this.patterns = patterns.ToArray();
            readers = new IIndexedReader[] { new StartIndexedReader() };
            Valid = true;
            Complete = this.patterns.Length == 0;
        }

        public bool Valid { get; private set;}

        public bool Complete { get; private set; }

        public void Write(char value)
        {
            readers = GetReaders().ToArray();

            foreach (IIndexedReader reader in readers)
                reader.Write(value);

            Valid = readers.Any(matcher => matcher.Valid);
            Complete = readers.Any(matcher => matcher.Complete && matcher.Index == patterns.Length - 1);
        }

        private IEnumerable<IIndexedReader> GetReaders()
        {
            foreach (IIndexedReader reader in readers)
            {
                if (reader.Valid)
                {
                    yield return reader;

                    int nextIndex = reader.Index + 1;
                    if (reader.Complete && nextIndex < patterns.Length)
                        yield return new IndexedReader(nextIndex, patterns[nextIndex].CreateReader());
                }
            }
        }

        private interface IIndexedReader
        {
            int Index { get; }
            bool Valid { get; }
            bool Complete { get; }
            void Write(char value);
        }

        private class IndexedReader : IIndexedReader
        {
            public IndexedReader(int index, IReader reader)
            {
                Index = index;
                Reader = reader;
            }

            public int Index { get; }
            public IReader Reader { get; }

            public bool Valid => Reader.Valid;

            public bool Complete => Reader.Complete;

            public void Write(char value)
            {
                Reader.Write(value);
            }
        }

        private class StartIndexedReader : IIndexedReader
        {
            private bool empty;

            public StartIndexedReader()
            {
                empty = true;
            }

            public int Index => -1;

            public bool Valid => empty;

            public bool Complete => empty;

            public void Write(char value)
            {
                empty = false;
            }
        }
    }
}
