using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Built-in prototypes and what comes with them: <c>call</c>, <c>apply</c> and <c>bind</c>, extending
    /// <c>Array.prototype</c> and the like (and each program having its own), <c>Object.prototype</c>'s methods,
    /// callable <c>Number</c>, <c>Boolean</c> and <c>Object</c>, conversions through <c>valueOf</c>, <c>toString</c> and
    /// <c>Symbol.toPrimitive</c>, <c>globalThis</c>, and <c>eval</c>.
    /// </summary>
    public class PrototypeTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // The README's example
            ("function greet(greeting) { return greeting + \", \" + this.name }\nconst hi = greet.call({name: \"Ann\"}, \"Hi\")\n" +
             "const hiBob = greet.bind({name: \"Bob\"}, \"Hi\")\nArray.prototype.last = function () { return this[this.length - 1] }\n" +
             "const three = [1, 2, 3].last()\nconst price = { amount: 5, valueOf() { return this.amount }, toString() { return \"$\" + this.amount } }\n" +
             "const doubled = price * 2\nconst text = `${price}`\nreturn [hi, hiBob(), three, doubled, text]",
             "[\"Hi, Ann\", \"Hi, Bob\", 3, 10, \"$5\"]"),

            // call, apply and bind
            ("function greet(greeting, mark) { return greeting + ', ' + this.name + mark }\nconst ann = { name: 'Ann' }\n" +
             "return [greet.call(ann, 'Hi', '!'), greet.apply(ann, ['Hey', '?']), greet.bind(ann, 'Yo')('.'), Math.max.apply(null, [1, 5, 2])]",
             "[\"Hi, Ann!\", \"Hey, Ann?\", \"Yo, Ann.\", 5]"),
            ("function Point(x) { this.x = x }\nconst P = Point.bind(null, 3)\nconst p = new P()\nreturn [p.x, p instanceof Point, P.name, Point.length, ((a, b = 1, ...c) => 0).length]",
             "[3, true, \"bound Point\", 1, 1]"),
            ("const f = function() { return this }.bind(5)\nreturn [f(), f.call(6)]", "[5, 5]"),
            ("return Array.prototype.map.call('abc', c => c.toUpperCase())", "ERROR map called on something that isn't a list"),
            ("return [typeof Function.prototype.call, (() => 1).call(), Math.max.name]", "[\"function\", 1, \"max\"]"),

            // Extending built-in prototypes; another program doesn't see it
            ("Array.prototype.last = function () { return this[this.length - 1] }\nString.prototype.shout = function () { return this.toUpperCase() + '!' }\n" +
             "Number.prototype.double = function () { return this * 2 }\nreturn [[1, 2, 3].last(), 'hi'.shout(), (4).double()]", "[3, \"HI!\", 8]"),
            ("return [typeof [].last, typeof 'x'.shout]", "[\"undefined\", \"undefined\"]"),
            ("Object.prototype.describe = function() { return 'I am ' + this.name }\nreturn [{name: 'o'}.describe(), Object.keys({a: 1})]", "[\"I am o\", [\"a\"]]"),

            // Object.prototype
            ("const o = { a: 1 }\nreturn [o.hasOwnProperty('a'), o.hasOwnProperty('toString'), 'toString' in o, o.valueOf() === o, o.propertyIsEnumerable('a')]",
             "[true, false, true, true, true]"),
            ("return [Object.prototype.toString.call([]), Object.prototype.toString.call(null), Object.prototype.toString.call(1), Object.prototype.toString.call(() => 1)]",
             "[\"[object Array]\", \"[object Null]\", \"[object Number]\", \"[object Function]\"]"),
            ("class A {}\nconst a = new A()\nreturn [A.prototype.isPrototypeOf(a), Object.prototype.isPrototypeOf(a), a.constructor === A, ({}).constructor === Object]",
             "[true, true, true, true]"),
            ("const bare = Object.create(null)\nreturn [typeof bare.hasOwnProperty, Object.getPrototypeOf({}) === Object.prototype]", "[\"undefined\", true]"),
            ("return [[1].hasOwnProperty(0), [1].hasOwnProperty(1), 'ab'.hasOwnProperty('length')]", "[true, false, true]"),

            // Callable globals
            ("return [Number('42'), Number(''), Number(10n), Number('x'), Number()]", "[42, 0, 10, NaN, 0]"),
            ("return [Boolean(''), Boolean('a'), Boolean(0), Object(null), Object(5)]", "[false, true, false, {}, 5]"),
            ("return [[] instanceof Array, (() => 1) instanceof Function, 1 instanceof Number, 'a' instanceof String]", "[true, true, false, false]"),
            ("return [Array.prototype === Object.getPrototypeOf([]), typeof Number.prototype.toFixed, String.prototype.constructor === String]", "[false, \"function\", true]"),

            // Conversions
            ("const money = { amount: 5, valueOf() { return this.amount }, toString() { return '$' + this.amount } }\n" +
             "return [money * 2, money + 1, `${money}`, String(money), money > 4, money == 5]", "[10, 6, \"$5\", \"$5\", true, true]"),
            ("const temp = { [Symbol.toPrimitive](hint) { return hint == 'number' ? 20 : hint == 'string' ? '20C' : 'default' } }\nreturn [+temp, `${temp}`, temp + '', temp * 1]",
             "[20, \"20C\", \"default\", 20]"),
            ("class Even { static [Symbol.hasInstance](n) { return n % 2 == 0 } }\nclass Tagged { get [Symbol.toStringTag]() { return 'Tagged' } }\n" +
             "return [4 instanceof Even, 3 instanceof Even, Object.prototype.toString.call(new Tagged()), String(new Tagged())]",
             "[true, false, \"[object Tagged]\", \"[object Tagged]\"]"),
            ("return [[] + [], [1, [2, 3]] + '', +[], +[7], +{}, [] == 0, [1] == 1, String(Symbol('s')), typeof (new Date(0) + 1), [1, 2].toString()]",
             "[\"\", \"1,2,3\", 0, 7, NaN, true, true, \"Symbol(s)\", \"string\", \"1,2\"]"),
            ("return { valueOf() { return {} }, toString() { return {} } } + 1", "ERROR Cannot convert object to primitive value"),
            ("return [`${{}}`, String(Map()), '' + Error('x'), '' + (x => x)]", "[\"[object Object]\", \"[object Map]\", \"Error: x\", \"(x) => { ... }\"]"),
            ("const list = [1]\nlist.push(list)\nreturn list.join('-')", "1-"),

            // globalThis
            ("globalThis.config = { debug: true }\nfunction check() { return config.debug }\nconfig = { debug: false }\n" +
             "return [check(), globalThis.Math === Math, typeof globalThis, globalThis.globalThis === globalThis]", "[false, true, \"object\", true]"),
            ("return typeof config", "undefined"),

            // eval is off unless the host allows it
            ("return eval('1 + 1')", "ERROR eval is turned off; the host can turn it on with Interpreter.AllowEval()"),
            ("return new Function('return 1')", "ERROR Function() is turned off; the host can turn it on with Interpreter.AllowEval()"),
        };

        public static IEnumerable<object[]> Programs => programs.Select(test => new object[] { test.Source, test.Expected });

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, SemicolonTests.Run(source));

        private static readonly (string Source, string Expected)[] evalPrograms =
        {
            ("let x = 10\nconst r = eval('x * 2')\neval('x = 3')\nreturn [r, x, eval(\"1; 2; 'last'\"), eval(42), eval('')]", "[20, 3, \"last\", 42, undefined]"),
            ("const add = new Function('a', 'b', 'return a + b')\nreturn [add(2, 3), add.name, add.length, Function('return 7')()]", "[5, \"anonymous\", 2, 7]"),
            ("let hidden = 1\nconst indirect = eval\nreturn [indirect('typeof hidden'), eval('typeof hidden')]", "[\"undefined\", \"number\"]"),
            ("function f() { let local = 'mine'; return eval('local') }\nreturn f()", "mine"),
            ("return eval('let a = 1;\\nlet b = 2\\na + b')", "3"),
            ("try { eval('1 +') } catch (e) { return e.message }", "Not complete: unexpected end of input at line 1, column 4"),
        };

        public static IEnumerable<object[]> EvalPrograms => evalPrograms.Select(test => new object[] { test.Source, test.Expected });

        [Theory]
        [MemberData(nameof(EvalPrograms))]
        public void RunsEvalWhenAllowed(string source, string expected)
        {
            using (Interpreter.AllowEval())
                Assert.Equal(expected, SemicolonTests.Run(source));
        }

        /// <summary>Two programs running at once each see only their own additions to the prototypes.</summary>
        [Fact]
        public void ProgramsRunningAtOnceKeepTheirOwnPrototypes()
        {
            string[] results = Enumerable.Range(0, 8).AsParallel().Select(i =>
                Interpreter.Run($"Array.prototype.tag = function() {{ return {i} }}\nlet sum = 0\nfor (let n = 0; n < 2000; n++) sum += [].tag()\nreturn sum / 2000").ToString()!).ToArray();
            Assert.Equal(Enumerable.Range(0, 8).Select(i => i.ToString()).ToArray(), results);
        }
    }
}
