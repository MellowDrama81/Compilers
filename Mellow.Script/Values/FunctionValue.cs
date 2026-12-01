using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Mellow.Script.Values
{
    public class FunctionValue : IFunction
    {
        public FunctionValue(Context context, Parameters parameters, IBlock body)
        {
            Parameters = parameters;
            Context = context;
            Body = body;
        }

        /// <summary>A function with plain named parameters, and optionally a rest parameter.</summary>
        public FunctionValue(Context context, IEnumerable<string> argumentNames, IBlock body, string? restName = null)
            : this(context, Parameters.FromNames(argumentNames, restName), body) { }

        public IValue this[IValue key] { get => UndefinedValue.Instance; set => throw new Exception("Functions have no settable properties"); }

        /// <summary>The parameters: names or patterns, with any defaults, and any rest parameter.</summary>
        public Parameters Parameters { get; }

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

            // Every argument is also in args, unless a parameter has that name. It's bound first, so defaults can use it.
            if (!Parameters.BindsArgs)
                innerContext.Add("args", new ListValue(values));

            // Parameters are bound in order, so a default can use the parameters before it: function(a, b = a * 2).
            IReadOnlyList<BindingElement> elements = Parameters.Elements;
            for (int i = 0; i < elements.Count; i++)
                elements[i].Receive(innerContext, i < values.Count ? values[i] : UndefinedValue.Instance);

            // The rest parameter is always a list, empty when there are no more arguments.
            Parameters.Rest?.Receive(innerContext, new ListValue(values.Skip(elements.Count)));

            return innerContext;
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
    }
}
