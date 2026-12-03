# Mellow.Compilers.Tests

xUnit test project for [Mellow.Compilers](../Mellow.Compilers/README.md), the grammar and parser library.

| File | Covers |
|---|---|
| `GrammarTests.cs` | A self-contained calculator grammar: precedence, chains of left-recursive rules, incremental parsing, incomplete input, long input (regression test for exponential and quadratic slowdowns), separated lists (including the empty-list constructor and trailing separators), and `Except` patterns |
| `KeywordTests.cs` | `[Keyword]` word boundaries, using a grammar that's ambiguous without them (`letter` as `let ter`): keywords followed by punctuation, at the end of a rule and of the input, extra word characters |
| `ParsersTests.cs` | The parser's features and failure modes:<ul><li>`[Pattern(typeof(...))]` tokens and token positions (`Index`)</li><li>lists with nonterminal and literal separators, and lists of literals</li><li>generic rules (`Wrapped<T> : IWrapped<T>`)</li><li>ignored patterns declared on a constructor or base class, or several at once</li><li>incremental parsing, reading incomplete input and where it goes wrong (`ParseException`), grammar mistakes</li><li>parallel parsing and deep nesting</li><li>guards that the work per character stays constant</li></ul> |
| `CostTests.cs` | `Cost`: the cheapest reading wins, in lists and in a rule's parameters, whatever order alternatives come in; and `[SameLine]`, including through a rule's trailing whitespace |
| `MatchersTests.cs` | Matchers driven character by character: literals, optional, repeat, sequences, alternatives, `Except`; how the factories normalise; structural equality and hashing (matchers are dictionary keys); `MatcherSource` caching |
| `PatternsTests.cs` | The built-in patterns (`IntegerPattern`, `DecimalPattern`, `NumberPattern`, `WhitespacePattern`), the building blocks and implicit conversions, `Pattern.Create` |
| `RulesTests.cs` | The single-character rules, `Not`/`Any`, and their structural equality and hashing |
| `ChainTests.cs` | The immutable chains that accumulate parsed values, including prefixes shared between parse paths |
| `UtilityTests.cs` | Finding a type's rules (including generic ones), `GenericArgumentResolver`, `TypeExtensions`, `Caster` |

The two work-per-character guards count parser steps and parse paths through internal diagnostics (`Parser<T>.Steps` and `Paths`, visible to this project). Both were checked by undoing the fixes they protect: without merging of equivalent paths, paths per character jump to about 200 on a 10-item list; without settling statuses from scratch, steps per character reach about 4,000 on a long expression.

The larger Mellow.EcmaScript grammar in [Mellow.EcmaScript.Tests](../Mellow.EcmaScript.Tests/README.md) exercises the library too.

## Running

```powershell
dotnet test Mellow.Compilers.Tests
```

## Measuring coverage

Both test projects collect coverage with coverlet:

```powershell
dotnet test Mellow.Compilers.sln --collect:"XPlat Code Coverage" --results-directory coverage
```

This writes one `coverage.cobertura.xml` per test project. Mellow.Compilers is exercised by both, so merge the two reports before reading the library's figures. Note that their file paths are relative to different source folders (each report's `<source>`).

At the last measurement (December 2026), with the reports merged:

| Assembly | Lines | Branches |
|---|---|---|
| Mellow.Compilers | 94.4% | 88.2% |
| Mellow.EcmaScript | 94.6% | 87.6% |

What's left uncovered is mostly small `Equals` overloads, indexers on primitive values, and defensive fallbacks. Coverage only shows code was run, not that every combination of inputs is right; the fuzz tests help with that.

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
