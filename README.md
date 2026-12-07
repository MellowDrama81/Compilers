# Mellow Compilers

A .NET library for defining a grammar **as ordinary C# classes**, plus a scripting language built with it.

With Mellow.Compilers you don't write a grammar file or run a code generator. Each class with a `[Nonterminal]` constructor is a grammar rule, and the constructor's parameters are the rule's symbols. Parsing a string returns a fully built object tree:

```csharp
public class Add : IExpression
{
    [Nonterminal]
    public Add(IExpression left, [Literal("+")] Token op, ITerm right) { ... }
}

IExpression expression = Parser.Parse<IExpression>("1 + 2 * 3");
```

## Projects

| Project | What it is |
|---|---|
| [Mellow.Compilers](Mellow.Compilers/README.md) | The parser library: attributes, tokens, patterns and the parsing engine. **Start here.** |
| [Mellow.EcmaScript](Mellow.EcmaScript/README.md) | A JavaScript-like scripting language (expressions, functions, `if`/`while`/`for`) whose grammar and interpreter are written with Mellow.Compilers. Scripts can call .NET objects. |
| [Mellow.Compilers.Cli](Mellow.Compilers.Cli/README.md) | A console scratchpad for trying and debugging grammars |
| [Mellow.EcmaScript.Cli](Mellow.EcmaScript.Cli/README.md) | A console app that runs one or more `.js` files with Mellow.EcmaScript, as scripts or as modules |
| [Mellow.Compilers.Tests](Mellow.Compilers.Tests/README.md) | Tests for the parser engine, using a small calculator grammar |
| [Mellow.EcmaScript.Tests](Mellow.EcmaScript.Tests/README.md) | Tests for the scripting language and .NET interop |

Dependencies run one way: `Mellow.Compilers.Cli` / `Mellow.EcmaScript.Cli` → `Mellow.EcmaScript` → `Mellow.Compilers`.

## Getting started

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build Mellow.Compilers.sln
```

```powershell
dotnet test Mellow.Compilers.sln
```

To use the library in another project, add a project reference to `Mellow.Compilers/Mellow.Compilers.csproj`. Then read the [Mellow.Compilers guide](Mellow.Compilers/README.md), which walks through a complete calculator grammar.
