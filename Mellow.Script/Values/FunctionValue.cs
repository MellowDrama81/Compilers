using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class FunctionValue
    {
        public FunctionValue(IEnumerable<string> argumentNames, IBlock body)
        {
            ArgumentNames = argumentNames.ToList().AsReadOnly();
            Body = body;
        }

        public IReadOnlyList<string> ArgumentNames { get; }
        public IBlock Body { get; }

        public IValue Call(Context context, IEnumerable<IValue> arguments)
        {
            Context innerContext = new Context(context);
            
            ListValue argumentList = new ListValue(arguments);

            innerContext.Add("args", argumentList);

            for(int i = 0; i < ArgumentNames.Count; i++)
            {
                string argumentName = ArgumentNames[i];
                IValue argumentValue = argumentList.Length > i ? argumentList[i] : UndefinedValue.Instance;
                innerContext.Add(argumentName, argumentValue);    
            }

            Body.Run(innerContext);

            return innerContext.Return ?? NullValue.Instance;
        }
    }
}
