namespace Mellow.EcmaScript.Values
{
    /// <summary>Formats lists and objects in a JavaScript-like way: <c>[1, "a"]</c>, <c>{a: 1}</c>.</summary>
    internal static class ValueFormatter
    {
        // Containers currently being formatted on this thread, so a list that contains itself prints "[...]".
        [ThreadStatic]
        private static HashSet<IValue>? inProgress;

        public static string FormatContainer(IValue container, string open, string close, string cycle, IEnumerable<string> parts)
        {
            inProgress ??= new HashSet<IValue>(ReferenceEqualityComparer.Instance);
            if (!inProgress.Add(container)) return cycle;
            try
            {
                return open + string.Join(", ", parts) + close;
            }
            finally
            {
                inProgress.Remove(container);
            }
        }

        /// <summary>Formats a value nested inside a list or object; strings are quoted so <c>["1"]</c> and <c>[1]</c> differ.</summary>
        public static string FormatNested(IValue value) => value switch
        {
            StringValue stringValue => "\"" + stringValue.Value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"",
            CharacterValue characterValue => "'" + characterValue.Value + "'",
            BooleanValue booleanValue => booleanValue.Value ? "true" : "false",
            _ => value.ToString() ?? "",
        };

        public static string FormatKey(IValue key) => key switch
        {
            StringValue stringKey => stringKey.Value,
            SymbolValue symbol => $"[{symbol}]",
            _ => FormatNested(key),
        };
    }
}
