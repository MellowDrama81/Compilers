# Mellow.Compilers.Tests

xUnit test project for [Mellow.Compilers](../Mellow.Compilers/README.md), the grammar and parser library.

| File | Covers |
|---|---|
| `GrammarTests.cs` | A self-contained calculator grammar: precedence, chains of left-recursive rules, incremental parsing, incomplete input, long input (regression test for exponential and quadratic slowdowns), separated lists (including the empty-list constructor and trailing separators), and `Except` patterns |
| `KeywordTests.cs` | `[Keyword]` word boundaries, using a grammar that's ambiguous without them (`letter` as `let ter`): keywords followed by punctuation, at the end of a rule and of the input, extra word characters |
| `ChainTests`, `MatchersTests`, `ParsersTests`, `PatternsTests`, `RulesTests`, `UtilityTests` | Empty placeholders that mirror the library's folders |

The larger Mellow.Script grammar in [Mellow.Script.Tests](../Mellow.Script.Tests/README.md) exercises the library too.

## Running

```powershell
dotnet test Mellow.Compilers.Tests
```

## Adding tests

Grammar classes can be declared right in the test file. The parser finds `[Nonterminal]` types in any loaded assembly, including this one:

```csharp
public class Greeting
{
    [Nonterminal]
    public Greeting([Literal("hello")] Token hello) { }
}

[Fact]
public void ParsesGreeting() => Assert.NotNull(Parser.Parse<Greeting>("hello"));
```

Give test grammars their own interfaces or base types, so they don't add alternatives to another grammar's rules.
