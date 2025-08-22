using Mellow.Compilers.Extensions;
using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class IgnoreThenParser : BaseParser
    {
        private readonly IMatcher ignore;
        private readonly IMatcher then;
        private TokenParser? ignoreParser;
        private TokenParser[]? parsers;

        public IgnoreThenParser(IMatcher ignore, IMatcher then)
        {
            this.ignore = ignore;
            this.then = then;
            ignoreParser = null;
            parsers = null;
        }

        protected override IEnumerable<BaseParser> Children => 
            (ignoreParser?.Status == ParserStatus.Invalid ? parsers : parsers?.Append(ignoreParser))!.Cast<BaseParser>();

        protected override void Write(char character)
        {
        }
                
        public override object Read()
        {
            BaseParser? completeParser = parsers?.FirstOrDefault(parser => parser.Status == ParserStatus.Complete);

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (ignoreParser is null)
            {
                ignoreParser = context.ParserGeneration.GetParser(ignore);
            }

            IEnumerable<TokenParser> currentParsers = parsers ?? context.ParserGeneration.GetParser(then).Yield();
            currentParsers = currentParsers.Where(parser => parser.Status != ParserStatus.Invalid);
            if (ignoreParser.Status == ParserStatus.Complete) currentParsers = currentParsers.Append(context.ParserGeneration.GetParser(then));
            
            parsers = currentParsers.ToArray();            
        }

        protected override ParserStatus DetermineStatus()
        {
            if(parsers!.Any(parser => parser.Status == ParserStatus.Complete)) 
                return ParserStatus.Complete;

            if (ignore.Valid || parsers!.Any(parser => parser.Status != ParserStatus.Invalid))
                return ParserStatus.Valid;

            return ParserStatus.Invalid;
        }
    }
}
