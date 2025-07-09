using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class Parser<T>
    {
        TypeMatcher? matcher = null;

        public void Write(Token token)
        {
            MatcherGeneration generation = new MatcherGeneration();
            if (matcher is null)
                matcher = generation.GetMatcher(typeof(T));

            matcher.Write(generation, token);
        }

        public T Read()
        {
            if (matcher is null || !matcher.Complete)
                throw new Exception("Not complete");

            return (T)matcher.Read();
        }
    }
}
