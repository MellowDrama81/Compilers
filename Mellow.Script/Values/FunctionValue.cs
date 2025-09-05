using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class FunctionValue : IFunction
    {
        public FunctionValue(Context context, IEnumerable<string> argumentNames, IBlock body)
        {
            ArgumentNames = argumentNames.ToList().AsReadOnly();
            Context = context;
            Body = body;
        }

        public IValue this[IValue key] { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public IReadOnlyList<string> ArgumentNames { get; }
        public Context Context { get; }
        public IBlock Body { get; }

        public IValue Call(IValue ThisValue, IEnumerable<IValue> arguments)
        {
            Context innerContext = new Context(Context);
            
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

        public bool Equals(IValue? other)
        {
            throw new NotImplementedException();
        }
    }
}
