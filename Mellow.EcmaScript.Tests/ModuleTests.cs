using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Modules: every form of <c>import</c> and <c>export</c>, live bindings, running each module once, cycles,
    /// top-level <c>await</c> in a module, re-exports, and the errors for missing modules and exports.
    /// </summary>
    public class ModuleTests
    {
        private static readonly Dictionary<string, string> library = new Dictionary<string, string>
        {
            ["math"] = "{ export const pi = 3; export function square(x) { return x * x; } export default function cube(x) { return x * x * x; } }",
            ["counter"] = "{ export let count = 0; export function increment() { count++; } }",
            ["logged"] = "{ export let runs = 0; runs++; export const value = 1; }",
            ["shapes"] = "{ export class Circle { constructor(r) { this.r = r; } area() { return 3 * this.r * this.r; } } export default class { name() { return \"anonymous\"; } } }",
            ["list"] = "{ const a = 1, b = 2; export { a, b as second }; export { a as default }; }",
            ["reexports"] = "{ export * from \"math\"; export { count as total } from \"counter\"; export * as counter from \"counter\"; }",
            ["slow"] = "{ export const answer = await Promise.resolve(42); }",
            ["broken"] = "{ export const x = 1; throw Error(\"module failed\"); }",
            ["ping"] = "{ import { pong } from \"pong\"; export function ping(n) { return n == 0 ? \"done\" : pong(n - 1); } }",
            ["pong"] = "{ import { ping } from \"ping\"; export function pong(n) { return ping(n); } }",
            ["anonymous"] = "{ export default function() { return \"anon\"; } }",
            ["arrow"] = "{ export default (x) => x + 1; }",
            ["duplicate"] = "{ export const a = 1; export { a }; }",
            ["syntax"] = "{ export const = 1; }",
            ["keywords"] = "{ const d = 4; export { d as default, d as if }; }",
            ["meta"] = "{ export const url = import.meta.url; export const same = import.meta === import.meta; }",
            ["geometry"] = "{ export const unit = 1; export function area(r) { return Math.PI * r * r; } export default class Circle { constructor(r) { this.r = r; } } }",
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ import { pi, square } from \"math\"; return [pi, square(4)]; }", "[3, 16]"),

            // import() loads a module while the program runs, giving a promise for its namespace.
            ("{ const m = await import(\"math\"); return [m.pi, m.square(5)]; }", "[3, 25]"),
            ("{ var name = \"ma\" + \"th\"; return (await import(name)).default(2); }", "8"),
            ("{ import * as a from \"math\"; const b = await import(\"math\"); return a === b; }", "true"),
            ("{ function load() { return import(\"math\").then(m => m.pi); } return await load(); }", "3"),
            ("{ return import(\"math\") instanceof Promise; }", "true"),
            ("{ try { await import(\"missing\"); } catch (e) { return e.message; } }", "Cannot find module 'missing'"),
            ("{ try { await import(\"broken\"); } catch (e) { return e.message; } }", "module failed"),
            ("{ var log = []; import(\"math\").then(() => log.push(\"loaded\")); log.push(\"first\"); await null; await null; return log; }", "[\"first\", \"loaded\"]"),

            // import.meta describes the module.
            ("{ import { url, same } from \"meta\"; return [url, same]; }", "[\"meta\", true]"),
            ("{ return [import.meta.url, typeof import.meta]; }", "[undefined, \"object\"]"),
            ("{ import cube from \"math\"; return [cube(2), cube.name]; }", "[8, \"cube\"]"),
            ("{ import cube, { pi as p } from \"math\"; return [cube(1), p]; }", "[1, 3]"),
            ("{ import * as m from \"math\"; return [m.pi, m.square(3), Object.keys(m)]; }", "[3, 9, [\"default\", \"pi\", \"square\"]]"),
            ("{ import cube, * as m from \"math\"; return cube === m.default; }", "true"),
            ("{ import { default as cube } from \"math\"; return cube(3); }", "27"),
            ("{ import {} from \"math\"; return 1; }", "1"),
            ("{ import { pi, } from \"math\"; return pi; }", "3"),

            // The README's example
            ("{ import Circle, { area as circleArea } from \"geometry\"; import * as geometry from \"geometry\"; " +
             "return [circleArea(2) > 12.56 && circleArea(2) < 12.57, new Circle(1), geometry.unit, geometry.default === Circle]; }", "[true, Circle {r: 1}, 1, true]"),

            // Live, read-only bindings
            ("{ import { count, increment } from \"counter\"; increment(); increment(); return count; }", "2"),
            ("{ import * as c from \"counter\"; c.increment(); return c.count; }", "1"),
            ("{ import { count } from \"counter\"; count = 5; }", "ERROR Assignment to constant variable 'count'"),
            ("{ import * as m from \"math\"; m.pi = 4; }", "ERROR Cannot assign to read only property 'pi' of a module namespace"),

            // A module runs once, before the importer's code, however many times it's imported.
            ("{ var early = value; import { value, runs } from \"logged\"; import * as again from \"logged\"; return [early, runs, again.runs]; }", "[1, 1, 1]"),
            ("{ import { log } from \"logged\"; }", "ERROR The requested module 'logged' does not provide an export named 'log'"),

            // Classes, default classes, export lists and re-exports
            ("{ import Anonymous, { Circle } from \"shapes\"; return [new Circle(2).area(), new Anonymous().name(), Anonymous.name]; }", "[12, \"anonymous\", \"default\"]"),
            ("{ import first, { a, second } from \"list\"; return [first, a, second]; }", "[1, 1, 2]"),
            ("{ import { pi, square, total, counter } from \"reexports\"; counter.increment(); return [pi, square(2), total, counter.count]; }", "[3, 4, 1, 1]"),
            ("{ import * as r from \"reexports\"; return r.default; }", "undefined"),
            ("{ import f from \"anonymous\"; import g from \"arrow\"; return [f(), f.name, g(1), g.name]; }", "[\"anon\", \"default\", 2, \"default\"]"),
            ("{ import d, { if as x } from \"keywords\"; return [d, x]; }", "[4, 4]"),

            // Top-level await in a module delays the import until it's done.
            ("{ import { answer } from \"slow\"; return answer; }", "42"),

            // Modules can import each other in a cycle.
            ("{ import { ping } from \"ping\"; return ping(3); }", "done"),

            // A program run directly can export too; it just has no importers.
            ("{ export const x = 1; export function f() { return x; } return f(); }", "1"),

            // Errors
            ("{ import { nothing } from \"math\"; }", "ERROR The requested module 'math' does not provide an export named 'nothing'"),
            ("{ import x from \"missing\"; }", "ERROR Cannot find module 'missing'"),
            ("{ import x from \"broken\"; }", "ERROR module failed"),
            ("{ import x from \"duplicate\"; }", "ERROR Duplicate export of 'a'"),
            ("{ import x from \"syntax\"; }", "ERROR Not complete: unexpected '=' at line 1, column 16"),
            ("{ function f() { export const x = 1; } f(); }", "ERROR export can only be used at the top level of a module"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected)
        {
            Context context = new Context { Modules = new ModuleLoader(library) };
            context.Add("log", new ListValue(new List<IValue>()));
            string actual;
            try
            {
                Parser.Parse<Block>(source).Run(context);
                actual = Show(context.Return);
            }
            catch (Exception exception) { actual = "ERROR " + exception.Message; }
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void ImportingWithoutALoaderFails() =>
            Assert.Equal("ERROR This program can't import modules: the host hasn't given it a ModuleLoader (Context.Modules)", Run("{ import x from \"m\"; }"));

        [Fact]
        public void HostsCanImportModules()
        {
            ModuleLoader loader = new ModuleLoader(library);
            IValue math = loader.Import("math");
            Assert.Equal("3", math[new StringValue("pi")].ToString());
            Assert.Same(math, loader.Import("math"));
        }

        /// <summary>A failed module isn't kept, so importing it again runs it again.</summary>
        [Fact]
        public void FailedModulesCanBeRetried()
        {
            int runs = 0;
            ModuleLoader loader = new ModuleLoader(specifier => { runs++; return "{ throw Error(\"again\"); }"; });
            Assert.Throws<ScriptException>(() => loader.Import("m"));
            Assert.Throws<ScriptException>(() => loader.Import("m"));
            Assert.Equal(2, runs);
        }
    }
}
