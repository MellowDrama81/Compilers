# Mellow.Compilers.Cli

A small console app for experimenting with and debugging the parser. It isn't a finished command-line tool: it takes no arguments, and `Program.Main` holds whatever experiment is being worked on.

At the moment it parses a hard-coded Mellow.EcmaScript block one character at a time (`Parser<Block>.Write(char)`), so you can step through the parser in a debugger. The commented-out code below that shows how to run the parsed block against a `Context` and print the result.

## Running

```powershell
dotnet run --project Mellow.Compilers.Cli
```

It prints nothing by default. Set a breakpoint in [Program.cs](Program.cs), or uncomment the `Console.WriteLine` lines.

## Using it as a scratchpad

Edit `Main` to try a grammar or script:

```csharp
Block program = Parser.Parse<Block>("{ var a = 1; a += 2; return a; }");
Context context = new Context();
program.Run(context);
Console.WriteLine(context.Return);   // 3
```

`TestList.cs` is an example of an extra grammar rule defined in this assembly: a comma-separated list of identifiers. Because the parser finds rules in every loaded assembly, rules defined here can be mixed with Mellow.EcmaScript's.

The project references [Mellow.EcmaScript](../Mellow.EcmaScript/README.md), which in turn references [Mellow.Compilers](../Mellow.Compilers/README.md).
