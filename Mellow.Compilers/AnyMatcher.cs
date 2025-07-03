using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class AnyMatcher : IMatcher
    {
        private IMatcher[] matchers;
        public AnyMatcher(IEnumerable<IMatcher> matchers) 
        { 
            this.matchers = matchers.ToArray();
        }

        public bool Valid => matchers.Any();

        public bool Complete => matchers.Any(matcher => matcher.Complete);

        public virtual void Write(MatcherGeneration generation, Token token)
        {
            foreach (IMatcher matcher in matchers)
                matcher.Write(generation, token);

            matchers = matchers.Where(matcher => matcher.Valid).ToArray();
        }
        
        public object Read()
        {
            IMatcher? completeMatcher = matchers.FirstOrDefault(matcher => matcher.Complete);

            if (completeMatcher is null) throw new Exception("Not complete");

            return completeMatcher.Read();
        }
    }
}
