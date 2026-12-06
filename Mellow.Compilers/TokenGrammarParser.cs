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
    private sealed record Parameter(Type Type, TerminalAttribute? Terminal, int TerminalId, int Enable, int Disable)
    {
        private int nullable;
        private SymbolInContext? lastSymbol;
        private TerminalInContext? lastTerminal;

        /// <summary>This nonterminal in a context; a parameter is mostly read in one, so the last is kept.</summary>
        public SymbolInContext SymbolIn(int context)
        {
            SymbolInContext? last = lastSymbol;
            if (last is not null && last.Context == context) return last;
            return lastSymbol = SymbolInContext.Of(Type, context);
        }

        /// <summary>This terminal in a context, kept like <see cref="SymbolIn"/>.</summary>
        public TerminalInContext TerminalIn(int context)
        {
            TerminalInContext? last = lastTerminal;
            if (last is not null && last.Context == context) return last;
            return lastTerminal = TerminalInContext.Of(this, context);
        }

        /// <summary>Whether this nonterminal parameter can match nothing; see <see cref="IsNullable"/>.</summary>
        public bool Nullable
        {
            get
            {
                if (nullable == 0) nullable = IsNullable(Type) ? 1 : 2;
                return nullable == 1;
            }
        }
    }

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
    /// The collections a chart uses while it is being filled and processed. Only a few charts are live at a time, so
    /// a frozen chart hands its workspace, cleared, to the next chart: a long source then parses without allocating
    /// these collections for every token.
    /// </summary>
    private sealed class Workspace
    {
        public Dictionary<Item, Progress> Items { get; } = new();
        public Queue<Item> Pending { get; } = new();
        public Dictionary<Item, TerminalMatch> FallbackTerminals { get; } = new();
        public Dictionary<(Type Symbol, int Context), HashSet<Item>> Waiting { get; } = new();
        public Dictionary<(Type Symbol, int Origin, int Context), Match> Complete { get; } = new();
        public Stack<HashSet<Item>> SpareSets { get; } = new();

        // Facts about the chart using this workspace, by SymbolInContext and TerminalInContext id. An entry belongs to
        // the chart only when its stamp is the chart's, so a reused workspace needs no clearing.
        public int[] StartStamps = [];
        public bool[] Starts = [];
        public int[] ReadStamps = [];
        public TerminalMatch?[] Reads = [];

        public static void Ensure<T>(ref int[] stamps, ref T[] values, int id)
        {
            if (id < stamps.Length) return;
            int length = Math.Max(id + 1, stamps.Length * 2);
            Array.Resize(ref stamps, length);
            Array.Resize(ref values, length);
        }

        public void Clear()
        {
            Items.Clear();
            Pending.Clear();
            FallbackTerminals.Clear();
            foreach (HashSet<Item> waiting in Waiting.Values)
            {
                waiting.Clear();
                SpareSets.Push(waiting);
            }
            Waiting.Clear();
            Complete.Clear();
        }
    }

    private readonly record struct WaitGroup(Type Symbol, int Context, (Item Item, Progress Progress)[] Waiters);

    /// <summary>
    /// The items at one source offset. Charts are processed in offset order and nothing adds to a chart once it has
    /// been processed, so <see cref="Freeze"/> then keeps only what later completions read: the items waiting on each
    /// symbol, with their progress.
    /// </summary>
    private sealed class Chart(int offset, int stamp, Workspace workspace)
    {
        private static readonly WaitGroup[] none = [];
        private Dictionary<(Type Symbol, int Context), (Item Item, Progress Progress)[]>? frozenIndex;

        private Workspace? workspace = workspace;

        public int Offset { get; } = offset;
        /// <summary>Tells this chart's entries in its workspace's arrays from earlier charts' entries.</summary>
        public int Stamp { get; } = stamp;
        public Workspace Workspace => workspace!;
        public Dictionary<Item, Progress> Items => workspace!.Items;
        public Queue<Item> Pending => workspace!.Pending;
        public Dictionary<Item, TerminalMatch> FallbackTerminals => workspace!.FallbackTerminals;
        public Dictionary<(Type Symbol, int Context), HashSet<Item>> Waiting => workspace!.Waiting;
        public Dictionary<(Type Symbol, int Origin, int Context), Match> Complete => workspace!.Complete;
        /// <summary>After <see cref="Freeze"/>, the items waiting on each symbol and context.</summary>
        public WaitGroup[]? Frozen { get; private set; }
        public bool ConsumedInput { get; set; }

        public HashSet<Item> NewWaitingSet() => workspace!.SpareSets.TryPop(out HashSet<Item>? set) ? set : new();

        /// <summary>Keeps the waiting items and returns the cleared workspace for reuse.</summary>
        public Workspace Freeze()
        {
            WaitGroup[] frozen = Waiting.Count == 0 ? none : new WaitGroup[Waiting.Count];
            int group = 0;
            foreach (((Type symbol, int context), HashSet<Item> waiting) in Waiting)
            {
                var waiters = new (Item Item, Progress Progress)[waiting.Count];
                int index = 0;
                foreach (Item item in waiting) waiters[index++] = (item, Items[item]);
                frozen[group++] = new WaitGroup(symbol, context, waiters);
            }
            // A few groups are searched faster than hashed; a chart where many expressions start can have dozens.
            if (frozen.Length > 8)
                frozenIndex = frozen.ToDictionary(entry => (entry.Symbol, entry.Context), entry => entry.Waiters);
            Frozen = frozen;
            Workspace released = workspace!;
            workspace = null;
            released.Clear();
            return released;
        }

        public (Item Item, Progress Progress)[]? WaitersFor(Type symbol, int context)
        {
            if (frozenIndex is not null) return frozenIndex.GetValueOrDefault((symbol, context));
            foreach (WaitGroup entry in Frozen!)
                if (entry.Symbol == symbol && entry.Context == context) return entry.Waiters;
            return null;
        }

        public void Add(Item item, Progress progress)
        {
            if (Items.TryGetValue(item, out Progress? previous) && previous.Cost <= progress.Cost) return;
            Items[item] = progress;
            Pending.Enqueue(item);
        }

        /// <summary>Reads a terminal here, once per terminal and context: many items read the same one.</summary>
        public TerminalMatch? Read(TerminalInContext terminal, ITokenSource source)
        {
            Workspace space = workspace!;
            int id = terminal.Id;
            if (id < space.ReadStamps.Length && space.ReadStamps[id] == Stamp) return space.Reads[id];
            TerminalMatch? read = source.TryRead(Offset, terminal.Context, terminal.Terminal, out TerminalMatch found)
                ? found : null;
            Workspace.Ensure(ref space.ReadStamps, ref space.Reads, id);
            space.ReadStamps[id] = Stamp;
            space.Reads[id] = read;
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

    /// <summary>
    /// A nonterminal in one grammar context, numbered so that a chart can record whether it starts there in an array
    /// rather than a dictionary.
    /// </summary>
    private sealed class SymbolInContext(Type symbol, int context, int id)
    {
        private static readonly ConcurrentDictionary<(Type Symbol, int Context), SymbolInContext> all = new();
        private static int count;
        private TerminalInContext[]? first;

        public Type Symbol { get; } = symbol;
        public int Context { get; } = context;
        public int Id { get; } = id;

        public static SymbolInContext Of(Type symbol, int context) => all.GetOrAdd((symbol, context),
            static key => new SymbolInContext(key.Symbol, key.Context, Interlocked.Increment(ref count) - 1));

        /// <summary>
        /// The terminals, each in the context it is read in, that can come first in this symbol: the first terminal of
        /// each rule, after any leading nullable nonterminals, and the first terminals of those nonterminals.
        /// </summary>
        public TerminalInContext[] First => first ??= FindFirst();

        private TerminalInContext[] FindFirst()
        {
            HashSet<(Type, int)> visited = [];
            HashSet<TerminalInContext> terminals = [];
            Stack<(Type Symbol, int Context)> pending = new([(Symbol, Context)]);
            while (pending.TryPop(out (Type Symbol, int Context) next))
            {
                if (!visited.Add(next)) continue;
                foreach (Rule rule in grammar.GetOrAdd(next.Symbol, ParseState.CreateRules))
                    foreach (Parameter parameter in rule.Parameters)
                    {
                        int inner = (next.Context & ~parameter.Disable) | parameter.Enable;
                        if (parameter.Terminal is not null)
                        {
                            terminals.Add(TerminalInContext.Of(parameter, inner));
                            break;
                        }
                        pending.Push((parameter.Type, inner));
                        if (!parameter.Nullable) break;
                    }
            }
            return terminals.ToArray();
        }
    }

    /// <summary>A terminal in one grammar context, numbered so that a chart can keep its reads in an array.</summary>
    private sealed class TerminalInContext(TerminalAttribute terminal, int context, int id)
    {
        private static readonly ConcurrentDictionary<(int Terminal, int Context), TerminalInContext> all = new();
        private static int count;

        /// <summary>One of the equal attributes: a token source sees only the name and lexical goal.</summary>
        public TerminalAttribute Terminal { get; } = terminal;
        public int Context { get; } = context;
        public int Id { get; } = id;

        public static TerminalInContext Of(Parameter parameter, int context) =>
            all.GetOrAdd((parameter.TerminalId, context), static (key, terminal) =>
                new TerminalInContext(terminal, key.Context, Interlocked.Increment(ref count) - 1),
                parameter.Terminal!);
    }

    private sealed class ParseState(ITokenSource source)
    {
        private readonly Dictionary<int, Chart> charts = new();
        private readonly Stack<Workspace> workspaces = new();
        private int stamps;
        private readonly PriorityQueue<int, int> pendingOffsets = new();
        private int furthest;

        public object Parse(Type start, int context, Action<TokenParseNode>? validate)
        {
            Predict(start, 0, context, ChartAt(0));
            Match? result = null;
            while (pendingOffsets.Count > 0)
            {
                int offset = pendingOffsets.Dequeue();
                furthest = offset;
                Chart chart = charts[offset];
                AdvanceChart(chart, offset);
                if (chart.Complete.TryGetValue((start, 0, context), out Match? match) &&
                    (result is null || match.Cost < result.Cost) && source.IsEnd(offset))
                    result = match;
                workspaces.Push(chart.Freeze());
                // Nothing waits here, so no completion will look this chart up again.
                if (chart.Frozen!.Length == 0) charts.Remove(offset);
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
            Workspace space = workspaces.TryPop(out Workspace? reused) ? reused : new Workspace();
            chart = new Chart(offset, ++stamps, space);
            charts.Add(offset, chart);
            pendingOffsets.Enqueue(offset, offset);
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
                if (chart.Read(parameter.TerminalIn(context), source) is not TerminalMatch match) return;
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
                waiting = chart.NewWaitingSet();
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
            if (!charts.TryGetValue(item.Origin, out Chart? origin)) return;
            if (origin.Frozen is not null)
            {
                if (origin.WaitersFor(item.Rule.Symbol, item.Context) is { } waiters)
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
                if (parameter.Terminal is not null) return chart.Read(parameter.TerminalIn(inner), source) is not null;
                if (Starts(chart, parameter.SymbolIn(inner))) return true;
                if (!parameter.Nullable) return false;
            }
            return true;
        }

        /// <summary>Whether a symbol can start at a chart's offset: whether a first terminal of it matches.</summary>
        private bool Starts(Chart chart, SymbolInContext symbol)
        {
            Workspace space = chart.Workspace;
            int id = symbol.Id;
            if (id < space.StartStamps.Length && space.StartStamps[id] == chart.Stamp) return space.Starts[id];
            bool starts = false;
            foreach (TerminalInContext terminal in symbol.First)
            {
                if (chart.Read(terminal, source) is null) continue;
                starts = true;
                break;
            }
            Workspace.Ensure(ref space.StartStamps, ref space.Starts, id);
            space.StartStamps[id] = chart.Stamp;
            space.Starts[id] = starts;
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
