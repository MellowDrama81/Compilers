# Mellow.EcmaScript.Cli

A console app that runs one or more `.js` files with [Mellow.EcmaScript](../Mellow.EcmaScript/README.md), in the order given, on one shared global environment: what an earlier file declares, a later one can use, and every module sees the same globals.

```powershell
dotnet run --project Mellow.EcmaScript.Cli -- app.js
```

## Command line

```
Mellow.EcmaScript.Cli [options] <file> [<file> ...]
```

| Argument | Meaning |
|---|---|
| `<file> ...` | One or more files to run, in order. A file ending in `.mjs` runs as an ECMAScript module; any other file runs as a script. |
| `--module`, `-m` | Run every file as a module, whatever its extension. |
| `--` | Treat every argument after it as a file name, so a file can start with `-`. |
| `--help`, `-h` | Print usage. |

Exit codes: `0` every file ran. `1` a file was missing, didn't parse, or threw — execution stops at the first failing file, and the error goes to standard error with the script stack trace when there is one. `2` the command line was wrong.

## Scripts and modules

Every file runs on one `EcmaScriptRuntime` and its module graph, so scripts share their globals the way pages share `<script>` tags:

```js
// greeting.js
var name = "world";

// hello.js
console.log(`Hello, ${name}!`);
```

```powershell
PS> dotnet run --project Mellow.EcmaScript.Cli -- greeting.js hello.js
Hello, world!
```

Modules resolve their imports against their own directory, whatever the path the app was run from, and a bare specifier resolves the same way as a relative one:

```js
// numbers.mjs
export const base = 40;

// main.mjs
import { base } from "./numbers.mjs";
console.log(`the answer is ${base + 2}`);
```

- A module's top-level `await` completes before the next file runs; a script can load modules with dynamic `import()`.
- `import data from "./data.json" with { type: "json" }` loads a JSON module.
- Timers are on: `setTimeout` and `setInterval` work, and a module awaiting one waits in real time, as in Node. An interval nobody clears keeps the app running.
- A module that, after its jobs and timers have drained, is still awaiting work the host never delivers fails the run with an error rather than hanging.

## The host's `console`

The app adds one global beyond the language's built-ins: a `console` object whose `log`, `info` and `debug` methods write to standard output, and whose `warn` and `error` methods write to standard error. Arguments print space-separated, as the engine formats them: strings bare, objects `{x: 1}`, lists `[1, 2]`, errors `Error: message`.

```js
console.log("Hello,", { name: "Ann" }, [1, 2]);   // Hello, {name: "Ann"} [1, 2]
```

Everything else the files can do is exactly Mellow.EcmaScript's language surface; see its [README](../Mellow.EcmaScript/README.md) for what that covers, and the [standards embedding](../Mellow.EcmaScript/README.md#standards-execution) section for the API this app calls.

## Relationship to the other projects

The project references [Mellow.EcmaScript](../Mellow.EcmaScript/README.md), which in turn references [Mellow.Compilers](../Mellow.Compilers/README.md). The sibling [Mellow.Compilers.Cli](../Mellow.Compilers.Cli/README.md) is a scratchpad for stepping through the parser in a debugger; this app is the one for running JavaScript files.
