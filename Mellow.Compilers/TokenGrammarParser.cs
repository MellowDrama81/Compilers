using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Mellow.Compilers.Parsers;

namespace Mellow.Compilers;

/// <summary>
/// Parses constructor-defined rules over source offsets. Each terminal can request its own lexical goal.
/// </summary>
public static class TokenGrammarParser
{
    private static readonly ConcurrentDictionary<Type, Rule[]> grammar = new();

    public static T Parse<T>(ITokenSource source, int grammarContext = 0, Action<TokenParseNode>? validate = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (T)new ParseState(source).Parse(typeof(T), grammarContext, validate);
    }

    private static readonly ConcurrentDictionary<(string Name, int LexicalGoal), int> terminalIds = new();
    private static int terminalCount;
    private static readonly Progress start = new(null, 0);

    /// <summary>
    /// A constructor parameter. <paramref name="TerminalId"/> numbers terminals by what a token source sees of them,
    /// their name and lexical goal, so the parameters of different rules share each read.
    /// </summary>
    private sealed record Parameter(Type Type, TerminalAttribute? Terminal, int TerminalId, int Enable, int Disable);

    /// <summary>A rule, compared by reference: items are hashed on every chart insertion.</summary>
    private sealed class Rule(Type symbol, ConstructorInfo constructor, Parameter[] parameters, int cost)
    {
        public Type Symbol { get; } = symbol;
        public ConstructorInfo Constructor { get; } = constructor;
        public Parameter[] Parameters { get; } = parameters;
        public int Cost { get; } = cost;
    }

    private readonly record struct Item(Rule Rule, int Origin, int Context, int Count);
    private sealed record Arguments(Arguments? Previous, object Value);
    private sealed record Progress(Arguments? Arguments, long Cost);

    private sealed record Match(Rule Rule, Progress Progress, int Origin)
    {
        public long Cost => Progress.Cost + Rule.Cost;

        public object Build(bool capture, out TokenParseNode? node)
        {
            Stack<Construction> ancestors = new();
            Construction current = new(this, capture);
            while (true)
            {
                if (current.Remaining is Arguments argument)
                {
                    current.Remaining = argument.Previous;
                    current.NextIndex--;
                    if (argument.Value is Match child)
                    {
                        ancestors.Push(current);
                        current = new Construction(child, capture);
                    }
                    else current.Store(argument.Value, null);
                    continue;
                }

                object value = current.Invoke(out node);
                if (!ancestors.TryPop(out Construction? parent)) return value;
                current = parent;
                current.Store(value, node);
            }
        }
    }

    private sealed class Construction
    {
        private readonly ConstructorInfo constructor;
        private readonly object[] arguments;
        private readonly TokenParseNode[]? children;
        private readonly int origin;

        public Construction(Match match, bool capture)
        {
            constructor = match.Rule.Constructor;
            origin = match.Origin;
            arguments = new object[match.Rule.Parameters.Length];
            children = capture ? new TokenParseNode[arguments.Length] : null;
            NextIndex = arguments.Length;
            Remaining = match.Progress.Arguments;
        }

        public int NextIndex { get; set; }
        public Arguments? Remaining { get; set; }

        public void Store(object value, TokenParseNode? child)
        {
            arguments[NextIndex] = value;
            if (children is not null) children[NextIndex] = child ?? new TokenParseNode(value, []);
        }

        public object Invoke(out TokenParseNode? node)
        {
            try
            {
                object value = constructor.Invoke(arguments);
                node = children is null ? null : new TokenParseNode(value, children) { Origin = origin };
                return value;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Throw(exception.InnerException);
                throw;
            }
        }
    }

    /// <summary>
    /// The items at one source offset. Charts are processed in offset order and nothing adds to a chart once it has
    /// been processed, so <see cref="Freeze"/> then keeps only what later completions read: the items waiting on each
    /// symbol, with their progress.
    /// </summary>
    private sealed class Chart(int offset)
    {
        private static readonly Dictionary<(Type Symbol, int Context), (Item Item, Progress Progress)[]> none = new();

        public int Offset { get; } = offset;
        public Dictionary<Item, Progress> Items { get; private set; } = new();
        public Queue<Item> Pending { get; private set; } = new();
        public Dictionary<Item, TerminalMatch> FallbackTerminals { get; private set; } = new();
        public Dictionary<(Type Symbol, int Context), HashSet<Item>> Waiting { get; private set; } = new();
        public Dictionary<(Type Symbol, int Origin, int Context), Match> Complete { get; private set; } = new();
        /// <summary>Terminal reads at this offset by terminal and context: many items read the same one.</summary>
        public Dictionary<(int Terminal, int Context), TerminalMatch?> Terminals { get; private set; } = new();
        /// <summary>Whether each symbol, in a context, can start at this offset.</summary>
        public Dictionary<(Type Symbol, int Context), bool> Starts { get; private set; } = new();
        public Dictionary<(Type Symbol, int Context), (Item Item, Progress Progress)[]>? Frozen { get; private set; }
        public bool ConsumedInput { get; set; }

        public void Freeze()
        {
            Frozen = Waiting.Count == 0 ? none : new(Waiting.Count);
            foreach (((Type, int) key, HashSet<Item> waiting) in Waiting)
                Frozen.Add(key, waiting.Select(item => (item, Items[item])).ToArray());
            Items = null!;
            Pending = null!;
            FallbackTerminals = null!;
            Waiting = null!;
            Complete = null!;
            Terminals = null!;
            Starts = null!;
        }

        public void Add(Item item, Progress progress)
        {
            if (Items.TryGetValue(item, out Progress? previous) && previous.Cost <= progress.Cost) return;
            Items[item] = progress;
            Pending.Enqueue(item);
        }

        public TerminalMatch? Read(Parameter parameter, TerminalAttribute terminal, int context, ITokenSource source)
        {
            if (!Terminals.TryGetValue((parameter.TerminalId, context), out TerminalMatch? read))
            {
                read = source.TryRead(Offset, context, terminal, out TerminalMatch found) ? found : null;
                Terminals.Add((parameter.TerminalId, context), read);
            }
            return read;
        }
    }

    private static readonly ConcurrentDictionary<Type, bool> nullable = new();

    /// <summary>Whether a symbol derives the empty string from nonterminals alone; terminals are nonempty.</summary>
    private static bool IsNullable(Type symbol)
    {
        if (nullable.TryGetValue(symbol, out bool known)) return known;
        HashSet<Type> symbols = [symbol];
        Queue<Type> pending = new([symbol]);
        while (pending.TryDequeue(out Type? next))
            foreach (Rule rule in grammar.GetOrAdd(next, ParseState.CreateRules))
                foreach (Parameter parameter in rule.Parameters)
                    if (parameter.Terminal is null && !nullable.ContainsKey(parameter.Type) &&
                        symbols.Add(parameter.Type))
                        pending.Enqueue(parameter.Type);
        HashSet<Type> empty = [];
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (Type candidate in symbols)
                if (!empty.Contains(candidate) && grammar[candidate].Any(rule => rule.Parameters.All(parameter =>
                        parameter.Terminal is null && (empty.Contains(parameter.Type) ||
                            nullable.TryGetValue(parameter.Type, out bool derived) && derived))))
                    changed = empty.Add(candidate) | changed;
        }
        foreach (Type candidate in symbols) nullable.TryAdd(candidate, empty.Contains(candidate));
        return nullable[symbol];
    }

    private static readonly ConcurrentDictionary<(Type Symbol, int Context), (Parameter Terminal, int Context)[]>
        firsts = new();

    /// <summary>
    /// The terminals, each with the context it is read in, that can come first in a symbol: the first terminal of each
    /// rule, after any leading nullable nonterminals, and the first terminals of the nonterminals before it.
    /// </summary>
    private static (Parameter Terminal, int Context)[] First(Type symbol, int context) =>
        firsts.GetOrAdd((symbol, context), static key =>
        {
            HashSet<(Type, int)> visited = [];
            Dictionary<(int, int), (Parameter, int)> terminals = new();
            Stack<(Type Symbol, int Context)> pending = new([key]);
            while (pending.TryPop(out (Type Symbol, int Context) next))
            {
                if (!visited.Add(next)) continue;
                foreach (Rule rule in grammar.GetOrAdd(next.Symbol, ParseState.CreateRules))
                    foreach (Parameter parameter in rule.Parameters)
                    {
                        int inner = (next.Context & ~parameter.Disable) | parameter.Enable;
                        if (parameter.Terminal is not null)
                        {
                            terminals.TryAdd((parameter.TerminalId, inner), (parameter, inner));
                            break;
                        }
                        pending.Push((parameter.Type, inner));
                        if (!IsNullable(parameter.Type)) break;
                    }
            }
            return terminals.Values.ToArray();
        });

    private sealed class ParseState(ITokenSource source)
    {
        private readonly Dictionary<int, Chart> charts = new();
        private readonly SortedSet<int> pendingOffsets = new();
        private int furthest;

        public object Parse(Type start, int context, Action<TokenParseNode>? validate)
        {
            Predict(start, 0, context, ChartAt(0));
            Match? result = null;
            while (pendingOffsets.Count > 0)
            {
                int offset = pendingOffsets.Min;
                pendingOffsets.Remove(offset);
                furthest = offset;
                Chart chart = charts[offset];
                AdvanceChart(chart, offset);
                if (chart.Complete.TryGetValue((start, 0, context), out Match? match) &&
                    (result is null || match.Cost < result.Cost) && source.IsEnd(offset))
                    result = match;
                chart.Freeze();
            }
            if (result is null) throw new TokenParseException(furthest);
            object value = result.Build(validate is not null, out TokenParseNode? tree);
            if (tree is not null) validate!(tree);
            return value;
        }

        private void AdvanceChart(Chart chart, int offset)
        {
            while (true)
            {
                while (chart.Pending.TryDequeue(out Item item)) Advance(chart, offset, item);
                if (chart.ConsumedInput || chart.FallbackTerminals.Count == 0) return;
                foreach ((Item item, TerminalMatch match) in chart.FallbackTerminals)
                    AdvanceTo(chart, item, chart.Items[item], match.Value, match.Cost);
                chart.FallbackTerminals.Clear();
            }
        }

        private Chart ChartAt(int offset)
        {
            if (charts.TryGetValue(offset, out Chart? chart)) return chart;
            chart = new Chart(offset);
            charts.Add(offset, chart);
            pendingOffsets.Add(offset);
            return chart;
        }

        private void Advance(Chart chart, int offset, Item item)
        {
            Progress progress = chart.Items[item];
            if (item.Count == item.Rule.Parameters.Length)
            {
                Complete(chart, item, new Match(item.Rule, progress, item.Origin));
                return;
            }

            Parameter parameter = item.Rule.Parameters[item.Count];
            int context = (item.Context & ~parameter.Disable) | parameter.Enable;
            if (parameter.Terminal is TerminalAttribute terminal)
            {
                if (chart.Read(parameter, terminal, context, source) is not TerminalMatch match) return;
                if (match.End < offset || match.Cost < 0 || match.OnlyAtOffendingToken && match.End != offset ||
                    !parameter.Type.IsInstanceOfType(match.Value))
                    throw new InvalidOperationException($"Invalid token source match for terminal '{terminal.Name}'");
                if (match.OnlyAtOffendingToken)
                {
                    chart.FallbackTerminals[item] = match;
                    return;
                }
                if (match.End > offset) chart.ConsumedInput = true;
                AdvanceTo(ChartAt(match.End), item, progress, match.Value, match.Cost);
                return;
            }

            var key = (parameter.Type, context);
            if (!chart.Waiting.TryGetValue(key, out HashSet<Item>? waiting))
            {
                // Predicted once per symbol and context: the rules' initial items never change.
                waiting = new HashSet<Item>();
                chart.Waiting.Add(key, waiting);
                Predict(parameter.Type, offset, context, chart);
            }
            waiting.Add(item);
            if (chart.Complete.TryGetValue((parameter.Type, offset, context), out Match? empty))
                AdvanceTo(chart, item, progress, empty, empty.Cost);
        }

        private void Complete(Chart destination, Item item, Match match)
        {
            var key = (item.Rule.Symbol, item.Origin, item.Context);
            if (destination.Complete.TryGetValue(key, out Match? previous) && previous.Cost <= match.Cost) return;
            destination.Complete[key] = match;
            Chart origin = charts[item.Origin];
            if (origin.Frozen is { } frozen)
            {
                if (frozen.TryGetValue((item.Rule.Symbol, item.Context), out (Item Item, Progress Progress)[]? waiters))
                    foreach ((Item waiter, Progress progress) in waiters)
                        AdvanceTo(destination, waiter, progress, match, match.Cost);
                return;
            }
            if (!origin.Waiting.TryGetValue((item.Rule.Symbol, item.Context), out HashSet<Item>? waiting)) return;
            foreach (Item waiter in waiting)
                AdvanceTo(destination, waiter, origin.Items[waiter], match, match.Cost);
        }

        /// <summary>
        /// Whether an item can make progress at a chart's offset. Most predicted items cannot: their next terminal, or
        /// every terminal their next nonterminal can start with, does not match the source there. Such items never
        /// complete, so they are not stored at all, and the charts hold only what the parse can use.
        /// </summary>
        private bool Viable(Chart chart, Rule rule, int index, int context)
        {
            Parameter[] parameters = rule.Parameters;
            for (; index < parameters.Length; index++)
            {
                Parameter parameter = parameters[index];
                int inner = (context & ~parameter.Disable) | parameter.Enable;
                if (parameter.Terminal is TerminalAttribute terminal)
                    return chart.Read(parameter, terminal, inner, source) is not null;
                if (Starts(chart, parameter.Type, inner)) return true;
                if (!IsNullable(parameter.Type)) return false;
            }
            return true;
        }

        /// <summary>Whether a symbol can start at a chart's offset: whether a first terminal of it matches.</summary>
        private bool Starts(Chart chart, Type symbol, int context)
        {
            if (chart.Starts.TryGetValue((symbol, context), out bool known)) return known;
            bool starts = false;
            foreach ((Parameter parameter, int inner) in First(symbol, context))
            {
                if (chart.Read(parameter, parameter.Terminal!, inner, source) is null) continue;
                starts = true;
                break;
            }
            chart.Starts.Add((symbol, context), starts);
            return starts;
        }

        private void AdvanceTo(Chart chart, Item item, Progress progress, object value, long cost)
        {
            Item next = item with { Count = item.Count + 1 };
            if (Viable(chart, next.Rule, next.Count, next.Context))
                chart.Add(next, new Progress(new Arguments(progress.Arguments, value), progress.Cost + cost));
        }

        private void Predict(Type symbol, int offset, int context, Chart chart)
        {
            foreach (Rule rule in grammar.GetOrAdd(symbol, CreateRules))
            {
                Item item = new(rule, offset, context, 0);
                if (Viable(chart, rule, 0, context)) chart.Add(item, start);
            }
        }

        internal static Rule[] CreateRules(Type symbol)
        {
            IEnumerable<Type> implementations = symbol.IsSealed
                ? [symbol]
                : ParserHelpers.GetNonterminalImplementations(symbol);
            Rule[] rules = implementations
                .SelectMany(type => type == symbol && symbol.IsDefined(typeof(TokenGrammarAttribute), inherit: false)
                    ? type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .Where(ParserHelpers.IsNonterminal)
                    : ParserHelpers.GetNonterminalConstructors(type))
                .Select(constructor =>
                {
                    int cost = constructor.GetCustomAttribute<NonterminalAttribute>()!.Cost;
                    if (cost < 0) throw new InvalidOperationException("Token grammar rules require nonnegative costs");
                    return new Rule(symbol, constructor, constructor.GetParameters().Select(parameter =>
                    {
                        GrammarContextAttribute? grammarContext = parameter.GetCustomAttribute<GrammarContextAttribute>();
                        TerminalAttribute? terminal = parameter.GetCustomAttribute<TerminalAttribute>();
                        int terminalId = terminal is null ? -1 : terminalIds.GetOrAdd(
                            (terminal.Name, terminal.LexicalGoal), _ => Interlocked.Increment(ref terminalCount));
                        return new Parameter(parameter.ParameterType, terminal, terminalId,
                            grammarContext?.Enable ?? 0, grammarContext?.Disable ?? 0);
                    }).ToArray(), cost);
                }).ToArray();
            if (rules.Length == 0) throw new InvalidOperationException($"No token grammar rule for {symbol}");
            return rules;
        }
    }
}
