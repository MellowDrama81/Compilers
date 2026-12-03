using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Destructuring in declarations, assignments, parameters and catch clauses, and default parameters.</summary>
    public class DestructuringTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Array patterns in declarations
            ("{ var [a, b] = [1, 2]; return [a, b]; }", "[1, 2]"),
            ("{ var [a, b, c] = [1]; return [a, b, c]; }", "[1, undefined, undefined]"),
            ("{ var [a] = [1, 2, 3]; return a; }", "1"),
            ("{ var [] = [1]; return 0; }", "0"),
            ("{ var [, b] = [1, 2]; return b; }", "2"),
            ("{ var [a, , c] = [1, 2, 3]; return [a, c]; }", "[1, 3]"),
            ("{ var [a,] = [1, 2]; return a; }", "1"),
            ("{ var [a, ...r] = [1, 2, 3]; return [a, r]; }", "[1, [2, 3]]"),
            ("{ var [...r] = [1, 2]; return r; }", "[1, 2]"),
            ("{ var [a, ...r] = [1]; return r; }", "[]"),
            ("{ var [a, ...[b, c]] = [1, 2, 3]; return [a, b, c]; }", "[1, 2, 3]"),
            ("{ var [[a, b], [c]] = [[1, 2], [3]]; return [a, b, c]; }", "[1, 2, 3]"),
            // Any iterable: strings, Sets and Maps, as for spread.
            ("{ var [a, b] = \"xy\"; return [a, b]; }", "[\"x\", \"y\"]"),
            ("{ var [a, b] = Set([5, 5, 6]); return [a, b]; }", "[5, 6]"),
            ("{ var [[k, v]] = Map([[\"a\", 1]]); return [k, v]; }", "[\"a\", 1]"),
            // Defaults apply only to undefined, and are evaluated only when used.
            ("{ var [a = 1, b = 2, c = 3] = [undefined, null, 0]; return [a, b, c]; }", "[1, null, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 9; }; var [a = f()] = [1]; var [b = f()] = []; return [a, b, calls]; }", "[1, 9, 1]"),
            ("{ var [a, b = a * 2] = [3]; return b; }", "6"),
            ("{ var [[a, b] = [1, 2]] = []; return [a, b]; }", "[1, 2]"),
            // Object patterns in declarations
            ("{ var {a, b} = {a: 1, b: 2}; return [a, b]; }", "[1, 2]"),
            ("{ var {a, missing} = {a: 1}; return [a, missing]; }", "[1, undefined]"),
            ("{ var {a: x, b: y} = {a: 1, b: 2}; return [x, y]; }", "[1, 2]"),
            ("{ var {a = 5, b: c = 6} = {a: undefined}; return [a, c]; }", "[5, 6]"),
            ("{ var {\"two words\": t, 0: z} = {\"two words\": 2, 0: \"zero\"}; return [t, z]; }", "[2, \"zero\"]"),
            ("{ var {a: {b: [c, d]}} = {a: {b: [7, 8]}}; return [c, d]; }", "[7, 8]"),
            ("{ var {a, ...rest} = {a: 1, b: 2, c: 3}; return [a, rest]; }", "[1, {b: 2, c: 3}]"),
            ("{ var {...all} = {a: 1}; return all; }", "{a: 1}"),
            ("{ var {a,} = {a: 1}; return a; }", "1"),
            ("{ var {} = {}; return 0; }", "0"),
            // Any value but null and undefined can be destructured as an object.
            ("{ var {length} = \"abc\"; return length; }", "3"),
            ("{ var {length, 0: first} = [4, 5]; return [length, first]; }", "[2, 4]"),
            ("{ var {size} = Set([1, 2]); return size; }", "2"),
            ("{ var {message, name} = TypeError(\"bad\"); return [name, message]; }", "[\"TypeError\", \"bad\"]"),
            ("{ var {missing} = 5; return missing; }", "undefined"),
            // Errors
            ("{ var [a] = 5; }", "ERROR 5 is not iterable, so it can't be destructured"),
            ("{ var [a] = {}; }", "ERROR {} is not iterable, so it can't be destructured"),
            ("{ var [a] = null; }", "ERROR null is not iterable, so it can't be destructured"),
            ("{ var {a} = null; }", "ERROR Cannot destructure null"),
            ("{ var {a} = undefined; }", "ERROR Cannot destructure undefined"),
            ("{ try { var {a} = null; } catch (e) { return e.name; } }", "TypeError"),
            ("{ var [a, a] = [1, 2]; return a; }", "2"),
            ("{ var [a]; }", "ERROR Not complete"),
            ("{ var {a}; }", "ERROR Not complete"),
            ("{ var [...r, a] = [1]; }", "ERROR Not complete"),
            ("{ var [...r,] = [1]; }", "ERROR Not complete"),
            ("{ var {...r, a} = {}; }", "ERROR Not complete"),
            ("{ var [a.b] = [1]; }", "ERROR Not complete"),
            ("{ var {a: 1} = {}; }", "ERROR Not complete"),
            // Assignment patterns
            ("{ var a = 1; var b = 2; [a, b] = [b, a]; return [a, b]; }", "[2, 1]"),
            ("{ var a; var b; ({a, b} = {a: 1, b: 2}); return [a, b]; }", "[1, 2]"),
            ("{ var a; var b; {a, b} = {a: 3, b: 4}; return [a, b]; }", "[3, 4]"),
            ("{ var o = {}; var l = []; [o.x, l[1] = 5] = [1]; return [o, l]; }", "[{x: 1}, [null, 5]]"),
            ("{ var o = {}; ({a: o.first, b: o[\"second\"]} = {a: 1, b: 2}); return o; }", "{first: 1, second: 2}"),
            ("{ var a; var r; [a, ...r] = [1, 2, 3]; return [a, r]; }", "[1, [2, 3]]"),
            ("{ var a; var rest; ({a, ...rest} = {a: 1, b: 2}); return rest; }", "{b: 2}"),
            ("{ var o = {}; [o.a, ...o.r] = [1, 2]; return o; }", "{a: 1, r: [2]}"),
            ("{ var a; var b; [a, [b]] = [1, [2]]; return [a, b]; }", "[1, 2]"),
            ("{ var a; var b; [a = 5, b = 6] = [undefined, 0]; return [a, b]; }", "[5, 0]"),
            ("{ var a; var b; ({a = 1, x: b = 2} = {}); return [a, b]; }", "[1, 2]"),
            ("{ var a; var b; [, a, , b] = [1, 2, 3, 4]; return [a, b]; }", "[2, 4]"),
            // An assignment's value is the whole right-hand side.
            ("{ var a; var b; var r = [a, b] = [1, 2]; return [r, a]; }", "[[1, 2], 1]"),
            // The right side is evaluated before anything is assigned.
            ("{ var l = [1, 2, 3]; [l[0], l[1]] = [l[1], l[0]]; return l; }", "[2, 1, 3]"),
            ("{ [missing] = [1]; }", "ERROR missing is not defined"),
            ("{ [1, 2] = [3, 4]; }", "ERROR Not complete"),
            ("{ var f; [f()] = [1]; }", "ERROR Not complete"),
            ("{ var o; [o?.a] = [1]; }", "ERROR Not complete"),
            // Parameters
            ("{ var f = function([a, b], {c}) { return [a, b, c]; }; return f([1, 2], {c: 3}); }", "[1, 2, 3]"),
            ("{ function f({name, age = 0}) { return name + \":\" + age; } return [f({name: \"a\"}), f({name: \"b\", age: 5})]; }", "[\"a:0\", \"b:5\"]"),
            ("{ var f = function({a} = {a: 9}) { return a; }; return [f(), f({a: 1})]; }", "[9, 1]"),
            ("{ var f = function(...[a, b]) { return [a, b]; }; return f(1, 2, 3); }", "[1, 2]"),
            ("{ var f = function(...{length}) { return length; }; return f(1, 2, 3); }", "3"),
            ("{ var f = function([a]) { return a; }; return f(); }", "ERROR undefined is not iterable, so it can't be destructured"),
            ("{ var pairs = [[1, \"a\"], [2, \"b\"]]; return pairs.map(function([n, s]) { return s + n; }); }", "[\"a1\", \"b2\"]"),
            ("{ var people = [{name: \"x\", age: 1}]; return people.map(function({name}) { return name; }); }", "[\"x\"]"),
            ("{ var f = function(arguments, ...rest) { return arguments; }; return f(1, 2); }", "1"),
            ("{ var f = function({arguments}) { return arguments; }; return f({arguments: 3}); }", "3"),
            ("{ var f = function([arguments]) { return arguments; }; return f([4]); }", "4"),
            // Default parameters
            ("{ var f = function(a, b = 2) { return [a, b]; }; return [f(1), f(1, 3), f(1, undefined), f(1, null)]; }", "[[1, 2], [1, 3], [1, 2], [1, null]]"),
            ("{ function g(a, b = a * 2, c = a + b) { return [a, b, c]; } return [g(1), g(1, 5)]; }", "[[1, 2, 3], [1, 5, 6]]"),
            ("{ var f = function(a = arguments.length) { return a; }; return [f(), f(undefined, 1)]; }", "[0, 2]"),
            ("{ var calls = 0; var f = function(a = calls += 1) { return a; }; f(1); f(); f(); return calls; }", "2"),
            ("{ var x = \"outer\"; var f = function(a = x) { var x = \"inner\"; return a; }; return f(); }", "outer"),
            ("{ var f = function(a = 1, ...r) { return [a, r]; }; return f(); }", "[1, []]"),
            // A default can't see later parameters. (Reading a name that doesn't exist gives undefined here, where
            // JavaScript throws.)
            ("{ var f = function(a = b, b = 1) { return [a, b]; }; return f(); }", "ERROR b is not defined"),
            // Catch clauses
            ("{ try { throw Error(\"boom\"); } catch ({message}) { return message; } }", "boom"),
            ("{ try { throw TypeError(\"t\"); } catch ({name, message: m}) { return name + \": \" + m; } }", "TypeError: t"),
            ("{ try { throw [1, 2]; } catch ([x, y]) { return x + y; } }", "3"),
            ("{ try { throw null; } catch ({message}) { return message; } }", "ERROR Cannot destructure null"),
            // In for loops, as for any declaration.
            ("{ var out = []; for (var [i, j] = [0, 10]; i < 3; i += 1) { j -= 1; out.push([i, j]); } return out; }", "[[0, 9], [1, 8], [2, 7]]"),
            // Plain literals still work where an expression starts with [ or {.
            ("{ var a = [1, 2]; var b = {c: 1}; return [a[0], b.c, [a][0], [...a]]; }", "[1, 1, [1, 2], [1, 2]]"),
            ("{ var x = [1]; x[0] = 2; return x; }", "[2]"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}
