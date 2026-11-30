# Mellow.Compilers.Tests

xUnit test project for [Mellow.Compilers](../Mellow.Compilers/README.md), the grammar and parser library.

The test classes (`ChainTests`, `MatchersTests`, `ParsersTests`, `PatternsTests`, `RulesTests`, `UtilityTests`) mirror the library's folders, but at the moment they're **empty placeholders**. The library is currently exercised through the grammar tests in [Mellow.Script.Tests](../Mellow.Script.Tests/README.md).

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
