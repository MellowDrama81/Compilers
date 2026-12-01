using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Mellow.Script.Values
{
    public class FunctionValue : IFunction
    {
        public FunctionValue(Context context, IEnumerable<string> argumentNames, IBlock body, string? restName = null)
        {
            ArgumentNames = argumentNames.ToList().AsReadOnly();
            RestName = restName;
            Context = context;
            Body = body;
        }

        public IValue this[IValue key] { get => UndefinedValue.Instance; set => throw new Exception("Functions have no settable properties"); }

        public IReadOnlyList<string> ArgumentNames { get; }

        /// <summary>The rest parameter (<c>...name</c>), which gets a list of the arguments after the named ones; or <c>null</c>.</summary>
        public string? RestName { get; }

        public Context Context { get; }
        public IBlock Body { get; }

        public IValue Call(IValue ThisValue, IEnumerable<IValue> arguments)
        {
            StackGuard.Check();

            Context innerContext = Bind(ThisValue, arguments);

            Body.Run(innerContext);

            if (innerContext.Jump != Jump.None)
                throw new Exception(innerContext.UnhandledJumpMessage());

            return innerContext.Return ?? NullValue.Instance;
        }

        /// <summary>
        /// A new scope with the parameters bound. It's a separate method, never inlined, so that its locals aren't on
        /// the stack while the body runs: that frame is repeated for every level of recursion, which sets how deep
        /// scripts can recurse before a RangeError.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private Context Bind(IValue thisValue, IEnumerable<IValue> arguments)
        {
            Context innerContext = new Context(Context, thisValue);
            List<IValue> values = arguments as List<IValue> ?? arguments.ToList();

            for (int i = 0; i < ArgumentNames.Count; i++)
                innerContext.Add(ArgumentNames[i], i < values.Count ? values[i] : UndefinedValue.Instance);

            // The rest parameter is always a list, empty when there are no more arguments.
            if (RestName is not null)
                innerContext.Add(RestName, new ListValue(values.Skip(ArgumentNames.Count)));

            // Every argument is also in args, unless a parameter has that name.
            if (RestName != "args" && !ArgumentNames.Contains("args"))
                innerContext.Add("args", new ListValue(values));

            return innerContext;
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
    }
}
