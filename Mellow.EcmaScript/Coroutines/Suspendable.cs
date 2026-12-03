using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Initialisers;

namespace Mellow.EcmaScript.Coroutines
{
    /// <summary>
    /// Which parts of a syntax tree can pause: those containing a <c>yield</c> or <c>await</c> that belongs to the
    /// function being run (not to a function nested in it). Only those need the resumable interpreter; everything else
    /// runs as usual, so code with no <c>yield</c> or <c>await</c> in it costs nothing extra.
    /// </summary>
    internal static class Suspendable
    {
        private static readonly ConditionalWeakTable<object, object> cache = new ConditionalWeakTable<object, object>();
        private static readonly ConditionalWeakTable<Type, Func<object, object?>[]> childGetters = new ConditionalWeakTable<Type, Func<object, object?>[]>();

        private static readonly object yes = true, no = false;

        /// <summary>
        /// Whether <paramref name="node"/> contains a <c>yield</c> or <c>await</c> of its own. Worked out once per node,
        /// since the resumable interpreter asks about each node it reaches, every time it reaches it.
        /// </summary>
        public static bool Contains(object node)
        {
            if (cache.TryGetValue(node, out object? known)) return (bool)known;
            bool result = Kind(node) ?? Children(node).Any(Contains);
            cache.AddOrUpdate(node, result ? yes : no);
            return result;
        }

        /// <summary>
        /// Whether a whole program has a top-level <c>await</c>. Asked once per run, so unlike <see cref="Contains"/>
        /// it remembers only the answer for the program, and stops at the first <c>await</c> it finds.
        /// </summary>
        public static bool ContainsAtTopLevel(Block program)
        {
            if (cache.TryGetValue(program, out object? known)) return (bool)known;
            bool result = false;
            Stack<object> waiting = new Stack<object>();
            waiting.Push(program);
            while (!result && waiting.Count > 0)
            {
                object node = waiting.Pop();
                if (Kind(node) is bool decided)
                    result = decided;
                else
                    foreach (object child in Children(node)) waiting.Push(child);
            }
            cache.AddOrUpdate(program, result ? yes : no);
            return result;
        }

        /// <summary>True for a <c>yield</c> or <c>await</c>, false for a nested function or class (which has its own), otherwise null.</summary>
        private static bool? Kind(object node) => node switch
        {
            Yield or YieldDelegate or Await or ForAwaitLoop => true,
            FunctionDeclaration or FunctionInitialiser or ArrowFunction or MethodLikeDefinition
                or ClassDeclaration or ClassExpression or FieldDefinition or StaticBlock => false,
            _ => null,
        };

        /// <summary>The syntax nodes directly inside <paramref name="node"/>: its properties that are nodes, or lists of them.</summary>
        private static IEnumerable<object> Children(object node)
        {
            foreach (Func<object, object?> getter in childGetters.GetValue(node.GetType(), FindChildGetters))
            {
                object? value = getter(node);
                switch (value)
                {
                    case ISourceNode child:
                        yield return child;
                        break;
                    case IEnumerable list and not string:
                        foreach (object? item in list)
                        {
                            if (item is ISourceNode element) yield return element;
                            else if (item is ITuple tuple)
                                for (int i = 0; i < tuple.Length; i++)
                                    if (tuple[i] is ISourceNode part) yield return part;
                        }
                        break;
                }
            }
        }

        /// <summary>Compiled getters for the properties of <paramref name="type"/> that can hold nodes, which are much faster than reflection.</summary>
        private static Func<object, object?>[] FindChildGetters(Type type) => type
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(property => property.GetIndexParameters().Length == 0 && property.GetMethod is not null && CanHoldNode(property.PropertyType))
            .Select(property =>
            {
                ParameterExpression node = Expression.Parameter(typeof(object));
                return Expression.Lambda<Func<object, object?>>(
                    Expression.Convert(Expression.Property(Expression.Convert(node, type), property), typeof(object)), node).Compile();
            })
            .ToArray();

        private static bool CanHoldNode(Type type) =>
            type == typeof(object) || typeof(ISourceNode).IsAssignableFrom(type) || type.IsInterface && type.IsAssignableFrom(typeof(ISourceNode))
            || type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type) && !typeof(Values.IValue).IsAssignableFrom(type);
    }
}
