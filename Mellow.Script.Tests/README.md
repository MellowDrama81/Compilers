# Mellow.Script.Tests

xUnit tests for [Mellow.Script](../Mellow.Script/README.md). Because the script grammar is built with [Mellow.Compilers](../Mellow.Compilers/README.md), these tests also cover the parser library end to end.

| File | Covers |
|---|---|
| `ArithmeticTests.cs` | Parsing and evaluating an arithmetic expression (`ISum`) with whitespace |
| `ScriptTests.cs` | Table-driven tests for the language: every operator and precedence level, compound and logical assignment, division and overflow, `==` with JavaScript's conversions and strict `===`, hoisting, closures in loops, number conversion and formatting (including division by zero and a non-English host culture), the recursion limit (including on a small-stack thread), statements, `if`/`else` (including dangling `else`), loops with `break`/`continue` (including labels), array and object literals, built-in list, string and number methods, the `Math`/`Number`/`Object` globals (including shadowing and read-only checks), `JSON.parse`/`stringify` (formatting, replacers, revivers, cycles, .NET objects), string escape sequences, dates (UTC and local components, parsing, rollover in setters, arithmetic, formats checked against the host time zone, .NET conversion), regular expressions (literals beside division, group numbering, flags and `lastIndex`, replacement patterns, `split`, the match timeout), exceptions (`throw`, `try`/`catch`/`finally` and their interaction with `return` and loops, `Error` and its subtypes, `cause`, rethrown .NET exceptions), `do`/`while` (body runs first, `continue` goes to the condition), `switch` (fall-through, `default` placement, case evaluation order, `break`/`continue`/`return` inside loops), comments (including commented-out code never running, and look-alikes such as `"http://..."` and `6 / 3`), functions and recursion, keyword-like identifiers (`variable`, `returnValue`, `elsewhere`) and keywords followed directly by punctuation (`return(x)`, `case"a":`), syntax errors, calling .NET objects from script, and a long program |
| `HostTests.cs` | Hosting: running a parsed program many times and on many threads at once, sharing variables with the host, `Evaluate` with a context, and interop edge cases (wrong argument counts, `params`, `null` results, structs) |
| `TimeZoneTests.cs` | Dates across daylight saving changes in New York and Sydney (skipped and repeated hours, 23- and 25-hour days, offsets and zone names), using `DateValue.UseTimeZone`, plus how that setting is scoped |
| `PrecedenceFuzzTests.cs` | 400 random expressions over all 14 precedence levels, printed with as few brackets as precedence allows, checked against evaluating their trees directly. Checked by making `-` right-associative, which it catches |
| `JsonFuzzTests.cs` | 300 random nested values (awkward strings, any finite double) round-tripped through `JSON.stringify` and `JSON.parse`, validated by .NET's JSON parser and checked for stable output; and 20,000 random doubles formatted and read back exactly. Checked by formatting with too few digits, which it catches |
| `MethodWrapperTests.cs` | Calling .NET methods from script values: overload selection, optional parameters, nulls, `void` methods, static methods, error cases |
| `ObjectWrapperTests.cs` | Wrapping .NET objects: property get/set with type conversion, read-only properties, hidden properties, overloaded indexers, method lookup |

## Running

```powershell
dotnet test Mellow.Script.Tests
```

## Writing tests

The usual pattern is to parse, then run or resolve against a fresh `Context`:

```csharp
[Fact]
public void ReturnsFromBlock()
{
    Block block = Parser.Parse<Block>("{ var a = 1; a += 2; return a; }");
    Context context = new Context();
    block.Run(context);
    Assert.Equal(new IntegerValue(3), context.Return);
}
```
