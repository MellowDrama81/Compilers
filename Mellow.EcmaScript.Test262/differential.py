"""Compare deterministic results of the standards runtime with V8 and SpiderMonkey.

Generates seeded cases for numeric conversions, Unicode case mapping and the evaluation order of built-in methods,
runs them in node, the SpiderMonkey shell and the Test262 worker, and reports every case where the two reference
engines agree and the runtime differs. Cases where the reference engines disagree are counted separately.

    python Mellow.EcmaScript.Test262/differential.py --suite artifacts/test262 \
        --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll \
        --spidermonkey artifacts/jsshell-161.0/js.exe
"""
import argparse
import json
import random
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent

# Serializes a result so that -0, NaN, undefined, symbols, BigInts and errors compare exactly.
HARNESS = r"""
function show(v, depth) {
    if (v === undefined) return "undefined";
    if (v === null) return "null";
    if (typeof v === "number") return Object.is(v, -0) ? "-0" : String(v);
    if (typeof v === "bigint") return v + "n";
    if (typeof v === "string") return JSON.stringify(v);
    if (typeof v === "symbol") return "symbol " + String(v.description);
    if (typeof v === "boolean") return String(v);
    if (typeof v === "function") return "function";
    if ((depth || 0) > 2) return "object";
    if (Array.isArray(v)) return "[" + v.map(function (x) { return show(x, (depth || 0) + 1); }).join(",") + "]";
    return "{" + Object.keys(v).map(function (k) { return k + ":" + show(v[k], (depth || 0) + 1); }).join(",") + "}";
}
var out = [];
for (var i = 0; i < cases.length; i++) {
    var r;
    try { r = show((0, eval)(cases[i])); }
    catch (e) { r = "throws " + (e && e.constructor && e.constructor.name); }
    out.push(r);
}
"""

SPECIAL = ["0", "-0", "1", "-1", "0.1", "0.5", "1.5", "2.5", "-2.5", "1e21", "1e-7", "123456789012345680000",
           "5e-324", "1.7976931348623157e308", "2**53", "2**53+2", "-(2**31)", "2**31", "2**32", "2**32+1",
           "2**64", "-(2**63)", "NaN", "Infinity", "-Infinity", "0.000001", "1e-6", "4.35", "1.005", "123.456",
           "0.1+0.2", "1/3", "2/3", "9.995", "1e300", "8.9e-324", "Math.PI", "Math.E", "999999999999999999999"]


def numeric_cases(rng, count):
    values = list(SPECIAL)
    for _ in range(count):
        kind = rng.random()
        if kind < 0.4:
            values.append(repr(rng.uniform(-1, 1) * 10 ** rng.randint(-30, 30)))
        elif kind < 0.7:
            values.append(str(rng.randint(-2 ** 60, 2 ** 60)))
        else:
            digits = "".join(rng.choice("0123456789") for _ in range(rng.randint(1, 25)))
            point = rng.randint(0, len(digits))
            values.append(digits[:point] + "." + digits[point:] + (f"e{rng.randint(-330, 310)}" if rng.random() < 0.3 else ""))
    cases = []
    for v in values:
        x = f"({v})"
        cases += [f"String({x})", f"{x}|0", f"{x}>>>0", f"Math.round({x})", f"Math.fround({x})",
                  f"{x}.toString({rng.choice([2, 3, 7, 8, 16, 36])})" if "." not in v and "e" not in v else f"Math.trunc({x})",
                  f"{x}.toFixed({rng.randint(0, 100)})", f"{x}.toPrecision({rng.randint(1, 100)})",
                  f"{x}.toExponential({rng.randint(0, 100)})", f"Number(String({x}))",
                  f"parseFloat(String({x}).slice(0, {rng.randint(1, 30)}))", f"Number({json.dumps(v.replace('**', 'e'))})",
                  f"BigInt.asIntN({rng.randint(0, 70)}, BigInt(Math.trunc({x}) || 0))",
                  f"BigInt.asUintN({rng.randint(0, 70)}, BigInt(Math.trunc({x}) || 0))",
                  f"Number(BigInt(Math.trunc({x}) || 0) * {rng.randint(1, 10**6)}n)",
                  f"new Float32Array([{x}])[0]", f"new Int8Array([{x}])[0]", f"new Uint8ClampedArray([{x}])[0]",
                  f"new Float16Array([{x}])[0]", f"{x} % {rng.choice(['3', '-0.7', '2**31', '1e-3', 'Infinity'])}",
                  f"{x} ** {rng.choice(['0.5', '-1', '3', '1/3', '-0'])}"]
    strings = ["''", "' 12 '", "'0x1F'", "'0b11'", "'0o7'", "'-0x1'", "'1_000'", "'1e1000'", "'.5'", "'5.'",
               "'+.e1'", "'\\u00a012'", "'Infinity'", "'-Infinity'", "'infinity'", "'12abc'", "'0.0000001'",
               "'\\u20281\\u2029'", "'00012'", "'-0'"]
    for s in strings:
        cases += [f"Number({s})", f"parseInt({s})", f"parseFloat({s})", f"parseInt({s}, 16)"]
        cases += [f"(function () {{ try {{ return BigInt({s}); }} catch (e) {{ return e.name; }} }})()"]
    return cases


def unicode_cases(start, stop):
    """Upper and lower case mappings of every code point in a range, as lists of code points."""
    return [f"(function () {{ var r = []; for (var c = {lo}; c < {min(lo + 2048, stop)}; c++) {{"
            f" if (c >= 0xD800 && c < 0xE000) continue; var s = String.fromCodePoint(c);"
            f" var u = s.toUpperCase(), l = s.toLowerCase(); if (u !== s || l !== s) r.push(c.toString(16) + ':' +"
            f" Array.from(u, x => x.codePointAt(0).toString(16)).join(' ') + '/' + Array.from(l, x => x.codePointAt(0).toString(16)).join(' '));"
            f" }} return r; }})()" for lo in range(start, stop, 2048)]


# Built-in methods whose observable reads and conversions should happen in the specified order.
ORDER_TARGETS = [
    ("Array.prototype", "[1, 2, 3]"), ("String.prototype", "'abc'"), ("Object", None), ("Reflect", None),
    ("Number.prototype", "1"), ("Math", None), ("JSON", None), ("Date.prototype", "new Date(0)"),
    ("Map.prototype", "new Map([[1, 2]])"), ("Set.prototype", "new Set([1])"), ("RegExp.prototype", "/a/g"),
    ("Promise", None), ("Array", None), ("String", None), ("Number", None), ("BigInt", None), ("Symbol", None),
    ("ArrayBuffer.prototype", "new ArrayBuffer(8)"), ("DataView.prototype", "new DataView(new ArrayBuffer(8))"),
    ("Object.getPrototypeOf(Uint8Array.prototype)", "new Uint8Array(4)"), ("Iterator.prototype", "[1, 2].values()"),
    ("Atomics", None), ("Intl.NumberFormat.prototype", "new Intl.NumberFormat('en')"),
]


def order_cases():
    """Calls each built-in method with logging arguments and a logging this value, and records the log."""
    cases = []
    prelude = ("var log = []; function arg(n) { return new Proxy({ valueOf: function () { log.push(n + ':valueOf'); return 1; },"
               " toString: function () { log.push(n + ':toString'); return 'x'; } }, { get: function (t, k, r) {"
               " if (typeof k === 'string') log.push(n + ':get ' + k); return Reflect.get(t, k, r); },"
               " has: function (t, k) { log.push(n + ':has ' + String(k)); return Reflect.has(t, k); } }); }"
               " function receiver(v) { if (v === null || typeof v !== 'object') return v; return new Proxy(v, {"
               " get: function (t, k) { log.push('this:get ' + String(k)); var x = Reflect.get(t, k);"
               " return typeof x === 'function' ? x.bind(t) : x; },"
               " has: function (t, k) { log.push('this:has ' + String(k)); return Reflect.has(t, k); },"
               " set: function (t, k, v) { log.push('this:set ' + String(k)); return Reflect.set(t, k, v); },"
               " defineProperty: function (t, k, d) { log.push('this:define ' + String(k)); return Reflect.defineProperty(t, k, d); },"
               " deleteProperty: function (t, k) { log.push('this:delete ' + String(k)); return Reflect.deleteProperty(t, k); },"
               " ownKeys: function (t) { log.push('this:ownKeys'); return Reflect.ownKeys(t); },"
               " getOwnPropertyDescriptor: function (t, k) { log.push('this:gopd ' + String(k)); return Reflect.getOwnPropertyDescriptor(t, k); } }); }")
    for owner, value in ORDER_TARGETS:
        value = value or "0"
        source = (f"(function () {{ {prelude} var owner = {owner}, names = Object.getOwnPropertyNames(owner).sort(), results = [];"
                  f" for (var i = 0; i < names.length; i++) {{ var d = Object.getOwnPropertyDescriptor(owner, names[i]);"
                  f" if (!d || typeof d.value !== 'function' || names[i] === 'constructor') continue;"
                  f" for (var argc = 0; argc <= 3; argc++) {{ log = []; var args = []; for (var a = 0; a < argc; a++) args.push(arg('a' + a));"
                  f" var outcome; try {{ var r = d.value.apply({value if value != '0' else 'owner'}, args); outcome = typeof r;"
                  f" if (r instanceof Promise) r.catch(function () {{}}); }}"
                  f" catch (e) {{ outcome = 'throws ' + (e && e.constructor && e.constructor.name); }}"
                  f" results.push(names[i] + '/' + argc + ' ' + outcome + ' ' + log.join(';')); }} }}"
                  f" return results; }})()")
        cases.append(source)
        if value != "0":
            cases.append(source.replace(f"d.value.apply({value}", f"d.value.apply(receiver({value})"))
    return cases


def ulps(a, b):
    """The distance between two finite results in units in the last place, or None if either is not a number."""
    try:
        x, y = float(a), float(b)
    except ValueError:
        return None
    if x != x or y != y or (x < 0) != (y < 0):
        return None
    return abs(struct.unpack("<q", struct.pack("<d", x))[0] - struct.unpack("<q", struct.pack("<d", y))[0])


# Traces every proxy trap on the objects a snippet passes to the operation under test.
TRACE = ("var log = []; function trace(name, target) { return new Proxy(target, { get: function (t, k, r) {"
         " log.push(name + '.get ' + String(k)); return Reflect.get(t, k, r); },"
         " has: function (t, k) { log.push(name + '.has ' + String(k)); return Reflect.has(t, k); },"
         " set: function (t, k, v, r) { log.push(name + '.set ' + String(k)); return Reflect.set(t, k, v, r); },"
         " ownKeys: function (t) { log.push(name + '.ownKeys'); return Reflect.ownKeys(t); },"
         " getOwnPropertyDescriptor: function (t, k) { log.push(name + '.gopd ' + String(k)); return Reflect.getOwnPropertyDescriptor(t, k); },"
         " defineProperty: function (t, k, d) { log.push(name + '.define ' + String(k)); return Reflect.defineProperty(t, k, d); },"
         " deleteProperty: function (t, k) { log.push(name + '.delete ' + String(k)); return Reflect.deleteProperty(t, k); },"
         " getPrototypeOf: function (t) { log.push(name + '.getPrototypeOf'); return Reflect.getPrototypeOf(t); },"
         " apply: function (t, h, a) { log.push(name + '.apply'); return Reflect.apply(t, h, a); },"
         " construct: function (t, a, n) { log.push(name + '.construct'); return Reflect.construct(t, a, n); } }); }"
         " function prim(name, value) { return { valueOf: function () { log.push(name + '.valueOf'); return value; },"
         " toString: function () { log.push(name + '.toString'); return String(value); } }; }")

ORDER_SNIPPETS = [
    # Intl option access order, one constructor each.
    "new Intl.Collator('en', trace('o', { usage: 'search', sensitivity: 'base', numeric: true, caseFirst: 'upper', collation: 'phonebk', ignorePunctuation: true }))",
    "new Intl.NumberFormat('en', trace('o', { style: 'currency', currency: 'EUR', currencyDisplay: 'name', minimumFractionDigits: 1, maximumFractionDigits: 3, roundingMode: 'halfEven', notation: 'compact', compactDisplay: 'long', useGrouping: 'min2', signDisplay: 'always', roundingIncrement: 1, roundingPriority: 'auto', trailingZeroDisplay: 'auto', numberingSystem: 'latn' }))",
    "new Intl.NumberFormat('en', trace('o', { style: 'unit', unit: 'meter', unitDisplay: 'long', minimumSignificantDigits: 2, maximumSignificantDigits: 4 }))",
    "new Intl.DateTimeFormat('en', trace('o', { weekday: 'long', era: 'short', year: 'numeric', month: 'long', day: '2-digit', dayPeriod: 'short', hour: 'numeric', minute: '2-digit', second: '2-digit', fractionalSecondDigits: 2, timeZoneName: 'short', timeZone: 'UTC', hour12: true, hourCycle: 'h23', calendar: 'gregory', numberingSystem: 'latn', formatMatcher: 'basic' }))",
    "new Intl.DateTimeFormat('en', trace('o', { dateStyle: 'long', timeStyle: 'short' }))",
    "new Intl.PluralRules('en', trace('o', { type: 'ordinal', minimumIntegerDigits: 2, maximumFractionDigits: 2 }))",
    "new Intl.RelativeTimeFormat('en', trace('o', { numeric: 'auto', style: 'short', numberingSystem: 'latn' }))",
    "new Intl.ListFormat('en', trace('o', { type: 'unit', style: 'narrow' }))",
    "new Intl.DisplayNames('en', trace('o', { type: 'language', style: 'short', fallback: 'none', languageDisplay: 'standard' }))",
    "new Intl.Segmenter('en', trace('o', { granularity: 'word' }))",
    "new Intl.DurationFormat('en', trace('o', { style: 'digital', years: 'long', hours: 'numeric', fractionalDigits: 2 }))",
    "new Intl.Locale('en', trace('o', { language: 'fr', script: 'Latn', region: 'CA', calendar: 'gregory', collation: 'emoji', hourCycle: 'h12', caseFirst: 'upper', numeric: true, numberingSystem: 'latn', firstDayOfWeek: 'mon' }))",
    "Intl.getCanonicalLocales(trace('l', ['en-us', 'FR']))",
    "new Intl.NumberFormat(trace('l', ['de', 'en']), trace('o', { localeMatcher: 'lookup' }))",
    "new Intl.NumberFormat('en').formatRange(prim('a', 1), prim('b', 2))",
    "new Intl.DateTimeFormat('en', { timeZone: 'UTC' }).formatRange(prim('a', 0), prim('b', 86400000))",
    "new Intl.DurationFormat('en').format(trace('d', { hours: 1, minutes: 2, seconds: 3, years: 1 }))",
    "(1234.5).toLocaleString(trace('l', ['en']), trace('o', { maximumFractionDigits: 0 }))",
    "'a'.localeCompare('b', trace('l', ['en']), trace('o', { sensitivity: 'base' }))",
    # Object model and conversions.
    "Object.assign({}, trace('s', { a: 1, b: 2, [Symbol.iterator]: 3 }))",
    "Object.defineProperties({}, trace('p', { a: trace('d', { value: 1, writable: true, enumerable: true, configurable: true, get: undefined }) }))",
    "({ ...trace('s', { a: 1, b: 2 }) })",
    "JSON.stringify(trace('v', { a: [1, { b: 2 }], toJSON: undefined }))",
    "JSON.stringify(trace('v', [1, 2]), null, 2)",
    "Object.entries(trace('o', { a: 1, b: 2 }))",
    "Object.fromEntries(trace('e', [['a', 1]]))",
    "Object.groupBy(trace('i', [1, 2, 3]), function (x) { return x % 2; })",
    "Array.from(trace('a', { length: 2, 0: 'x', 1: 'y' }))",
    "Array.prototype.concat.call([], trace('a', { length: 1, 0: 1, [Symbol.isConcatSpreadable]: true }))",
    "Array.prototype.splice.call(trace('a', [1, 2, 3, 4]), 1, 2, 'x')",
    "Array.prototype.sort.call(trace('a', [3, 1, 2]))",
    "Array.prototype.copyWithin.call(trace('a', [1, 2, 3, 4, 5]), 0, 3)",
    "Array.prototype.reverse.call(trace('a', [1, 2, , 4]))",
    "Array.prototype.flat.call(trace('a', [1, [2, [3]]]), 2)",
    "Array.prototype.toSpliced.call(trace('a', [1, 2, 3]), 1, 1)",
    "Array.prototype.with.call(trace('a', [1, 2]), prim('i', 1), 5)",
    "[].push.call(trace('a', { length: 0 }), 1, 2)",
    "Reflect.ownKeys(trace('o', { b: 1, 1: 2, a: 3, 0: 4, [Symbol.iterator]: 5 }))",
    "Function.prototype.apply.call(function () { return arguments.length; }, null, trace('a', { length: 2, 0: 1, 1: 2 }))",
    "Reflect.construct(function () {}, [], trace('n', function () {}))",
    "new (trace('C', class { constructor(a) { this.a = a; } }))(1)",
    "String.raw(trace('t', { raw: trace('r', ['a', 'b', 'c']) }), 1, 2)",
    "'abc'.replace(trace('r', { [Symbol.replace]: function (s, r) { log.push('replace'); return s; } }), 'x')",
    "'aXbX'.split(trace('s', /X/), 3)",
    "RegExp.prototype[Symbol.replace].call(trace('r', /b/g), 'abcb', '$&$&')",
    "RegExp.prototype[Symbol.split].call(trace('r', /b/), 'abcb')",
    "RegExp.prototype[Symbol.match].call(trace('r', /b/g), 'abcb')",
    "new RegExp(trace('p', /a/g))",
    "new RegExp(prim('p', 'a'), prim('f', 'g'))",
    "new Date(prim('y', 2020), prim('m', 1), prim('d', 2))",
    "Date.UTC(prim('y', 2020), prim('m', 1))",
    "new Date(0).setHours(prim('h', 1), prim('m', 2), prim('s', 3))",
    "Math.max(prim('a', 1), prim('b', NaN), prim('c', 3))",
    "Math.hypot(prim('a', 3), prim('b', 4))",
    "[prim('a', 2), prim('b', 1)].sort()",
    "prim('a', 1) + prim('b', 2)",
    "prim('a', 1) < prim('b', 2)",
    "prim('a', 1) == prim('b', 1)",
    "`${prim('a', 1)}${prim('b', 2)}`",
    "new Uint8Array(trace('a', [1, 2]))",
    "Uint8Array.from(trace('a', { length: 2, 0: 1, 1: 2 }))",
    "new Uint8Array(4).set(trace('a', { length: 2, 0: 1, 1: 2 }), 1)",
    "new DataView(new ArrayBuffer(8)).setInt16(prim('i', 2), prim('v', 3))",
    "new Map(trace('i', [[1, 2]]))",
    "new Set([1, 2]).union(trace('o', { size: 1, has: function () { return false; }, keys: function () { return [3].values(); } }))",
    "Iterator.from(trace('i', { next: function () { return { done: true }; } })).toArray()",
    "Promise.all(trace('i', [1]))",
    "Promise.resolve(trace('t', { then: undefined }))",
    "Object.getOwnPropertyDescriptors(trace('o', { a: 1 }))",
    "Object.freeze(trace('o', { a: 1 }))",
    "Object.isFrozen(trace('o', Object.preventExtensions({ a: 1 })))",
    "Object.prototype.toString.call(trace('o', { [Symbol.toStringTag]: 'T' }))",
    "trace('o', {}) instanceof trace('C', function () {})",
    "'a' in trace('o', {})",
    "(function () { var { a, b: [c] = [], ...rest } = trace('o', { a: 1, b: undefined, c: 3 }); return rest; })()",
    "(function () { var [a, , ...b] = trace('a', [1, 2, 3, 4]); return b; })()",
    "(function () { for (var x of trace('a', [1, 2])) break; })()",
    "(function () { var o = {}; [o.a, o.b] = trace('a', [1, 2]); return o; })()",
    "(function () { class C { [prim('k', 'x').toString()] = log.push('field'); static s = log.push('static'); } new C(); })()",
    "(function () { var o = trace('o', { a: 1 }); o.a += prim('v', 1); return o.a; })()",
    "(function () { var o = trace('o', { a: undefined }); o.a ??= 2; o.b ||= 3; return o; })()",
    "(function () { var o = trace('o', { a: { b: 1 } }); return o?.a?.b; })()",
    "(function () { var o = trace('o', { f: function () { return 1; } }); return o.f(prim('x', 1)); })()",
    "(function () { with (trace('scope', { x: 1 })) { x = 2; return typeof y; } })()",
    "(function () { var o = trace('o', [1]); return [...o, ...trace('p', 'ab')]; })()",
    "(function () { return delete trace('o', { a: 1 }).a; })()",
    "(function () { var g = function* () { try { yield 1; } finally { log.push('finally'); } }(); var [a] = g; return a; })()",
]


LOCALES = ["en-US", "de-DE", "fr-FR", "ja-JP", "ar-EG", "hi-IN", "zh-Hans-CN", "ru-RU", "es-419", "pt-BR", "he-IL",
           "th-TH-u-nu-thai", "en-IN", "sv-SE", "tr-TR"]


def intl_cases(rng):
    """Formatting and option resolution across locales; data-dependent results are reviewed against CLDR."""
    cases = []
    numbers = ["0", "-0", "1234567.891", "0.000123", "1e21", "-1.5", "2.5", "NaN", "Infinity", "123456789012345678901234567890n"]
    number_options = ["{}", "{ style: 'percent' }", "{ style: 'currency', currency: 'JPY' }",
                      "{ notation: 'scientific', maximumSignificantDigits: 3 }", "{ notation: 'engineering' }",
                      "{ maximumFractionDigits: 0, roundingMode: 'halfEven' }", "{ minimumIntegerDigits: 3, useGrouping: false }",
                      "{ signDisplay: 'exceptZero' }", "{ roundingIncrement: 5, maximumFractionDigits: 2, minimumFractionDigits: 2 }",
                      "{ maximumSignificantDigits: 2, roundingPriority: 'lessPrecision', maximumFractionDigits: 3 }"]
    for locale in LOCALES:
        for options in number_options:
            cases.append(f"new Intl.NumberFormat('{locale}', {options}).resolvedOptions()")
            for value in numbers:
                cases.append(f"new Intl.NumberFormat('{locale}', {options}).formatToParts({value}).map(p => p.type + ':' + p.value)")
        for options in ["{ dateStyle: 'full', timeStyle: 'long', timeZone: 'UTC' }", "{ year: 'numeric', month: 'short', day: 'numeric', timeZone: 'Asia/Tokyo' }",
                        "{ hour: 'numeric', minute: '2-digit', hourCycle: 'h11', timeZone: 'America/New_York' }",
                        "{ weekday: 'long', era: 'long', timeZone: 'UTC' }", "{ calendar: 'islamic-umalqura', dateStyle: 'medium', timeZone: 'UTC' }",
                        "{ calendar: 'hebrew', month: 'long', day: 'numeric', timeZone: 'UTC' }"]:
            cases.append(f"new Intl.DateTimeFormat('{locale}', {options}).resolvedOptions()")
            for time in [0, 1700000000000, -62198755200000, 8.64e15, rng.randint(0, 4102444800000)]:
                cases.append(f"new Intl.DateTimeFormat('{locale}', {options}).formatToParts({time}).map(p => p.type + ':' + p.value)")
        cases += [f"new Intl.PluralRules('{locale}').select({n})" for n in (0, 1, 2, 5, 11, 1.5)]
        cases += [f"new Intl.PluralRules('{locale}', {{ type: 'ordinal' }}).select({n})" for n in (1, 2, 3, 4, 11, 22)]
        cases += [f"new Intl.RelativeTimeFormat('{locale}', {{ numeric: 'auto' }}).formatToParts({n}, 'day').map(p => p.type + ':' + p.value)" for n in (-1, 0, 1, 3)]
        cases += [f"new Intl.ListFormat('{locale}', {{ type: 'disjunction' }}).format(['a', 'b', 'c'])"]
        cases += [f"new Intl.DisplayNames('{locale}', {{ type: '{t}' }}).of('{v}')" for t, v in
                  (("region", "DE"), ("language", "en-GB"), ("currency", "EUR"), ("script", "Cyrl"), ("calendar", "gregory"))]
        cases += [f"new Intl.Collator('{locale}').compare('{a}', '{b}')" for a, b in (("a", "B"), ("ä", "b"), ("resume", "résumé"), ("1", "a"))]
        cases += [f"Array.from(new Intl.Segmenter('{locale}', {{ granularity: 'word' }}).segment('Hello, world! 3.5'), s => s.segment)"]
        cases += [f"new Intl.Locale('{locale}').maximize().toString()", f"new Intl.Locale('{locale}').minimize().toString()",
                  f"new Intl.Locale('{locale}').getWeekInfo ? new Intl.Locale('{locale}').getWeekInfo() : null"]
    cases += [f"Intl.getCanonicalLocales({json.dumps(tag)})" for tag in
              ["EN-us", "zh-hant-tw", "sr-Latn-RS", "de-u-co-phonebk-ka-shifted", "und-x-private", "en-u-ca-islamicc", "iw", "sgn-GR", "art-lojban"]]
    cases += ["Intl.supportedValuesOf('timeZone').length", "Intl.supportedValuesOf('currency').length",
              "Intl.supportedValuesOf('numberingSystem')", "Intl.supportedValuesOf('unit')"]
    return cases


def snippet_cases():
    return [f"(function () {{ {TRACE} try {{ var r = ({snippet}); if (r instanceof Promise) r.catch(function () {{}}); }}"
            f" catch (e) {{ log.push('throws ' + (e && e.constructor && e.constructor.name)); }} return log; }})()"
            for snippet in ORDER_SNIPPETS]


def run_engine(command, cases, folder, printer):
    path = Path(folder) / "cases.js"
    path.write_text("var cases = " + json.dumps(cases) + ";\n" + HARNESS + f"\n{printer}(JSON.stringify(out));\n",
                    encoding="utf-8")
    result = subprocess.run(command + [str(path)], capture_output=True, text=True, encoding="utf-8")
    if result.returncode != 0:
        raise RuntimeError(f"{command[0]} failed: {result.stderr[-2000:]}")
    return json.loads(result.stdout.strip().splitlines()[-1])


def run_worker(options, cases):
    """Returns the runtime's result for each case, one worker request per batch of 200 cases."""
    requests, batches = [], [cases[i:i + 200] for i in range(0, len(cases), 200)]
    for batch in batches:
        source = ("var cases = " + json.dumps(batch) + ";\n" + HARNESS +
                  "\nthrow new Test262Error('RESULTS' + JSON.stringify(out));\n")
        requests.append(json.dumps({"file": "test/differential.js", "source": source, "mode": "sloppy",
                                    "includes": ["assert.js", "sta.js"], "async": False, "fullDetail": True}))
    output = subprocess.run(["dotnet", str(options.worker), str(options.suite), "--standards-runtime"],
                            input="\n".join(requests) + "\n", capture_output=True, text=True, encoding="utf-8").stdout
    results = []
    for line in output.splitlines():
        if not line.startswith("{"):
            continue
        response = json.loads(line)
        if response["stage"] in ("start-include", "start-runtime"):
            continue
        detail = response.get("detail") or ""
        if "RESULTS" not in detail:
            raise RuntimeError(f"Worker failed: {detail[:2000]}")
        results += json.loads(detail[detail.index("RESULTS") + len("RESULTS"):])
    if len(results) != len(cases):
        raise RuntimeError(f"Expected {len(cases)} results, got {len(results)}")
    return results


report_approximations = []
# Cases where both reference engines depart from the published algorithm and the runtime follows it, by a fragment
# of the case and the clause that decides it.
REFERENCE_DEVIATIONS = {
    "with (trace('scope', { x: 1 })) { x = 2;": (
        "Object Environment Record SetMutableBinding step 2 calls HasProperty before Set; V8 and SpiderMonkey skip it "
        "in sloppy code. https://tc39.es/ecma262/2026/#sec-object-environment-records-setmutablebinding-n-v-s"),
}


def same_text(a, c):
    """Both are formatToParts lists that join to the same string: only the part boundaries differ."""
    try:
        left, right = json.loads(a), json.loads(c)
    except ValueError:
        return False
    if not (isinstance(left, list) and isinstance(right, list)) or left == right or             not all(isinstance(x, str) and ":" in x for x in left + right):
        return False
    return "".join(x.split(":", 1)[1] for x in left) == "".join(x.split(":", 1)[1] for x in right)


# Intl results that ECMA-402 leaves to the implementation, where the runtime's CLDR 48 data or choice differs from the
# ICU 76 / CLDR 46 builds of both references. Each is a predicate over (case, reference result, runtime result).
INTL_DATA_CHOICES = [
    (lambda case, a, c: same_text(a, c),
     "same text, different part boundaries: CLDR sign and percent symbols carry bidi marks the references split into "
     "literal parts; the symbol strings are implementation-defined (ECMA-402 PartitionNumberPattern)."),
    (lambda case, a, c: "weekday: 'long', era: 'long'" in case,
     "the best-fit format matcher picks a different CLDR available format for weekday and era "
     "(ECMA-402 BestFitFormatMatcher is implementation-defined)."),
    (lambda case, a, c: "calendar: 'islamic-umalqura'" in case,
     "Umm al-Qura dates come from the observation table (.NET's for the runtime, ICU's for the references), which "
     "differ by a day for some months and outside the table's range; calendar calculations are implementation-defined."),
    (lambda case, a, c: "calendar: 'hebrew', month: 'long', day: 'numeric'" in case and ("'hi-IN'" in case or "'tr-TR'" in case),
     "the best-fit format matcher picks a different CLDR available format for a Hebrew month and day "
     "(field order in hi-IN, two-digit day in tr-TR)."),
]


def compare(name, cases, options, folder, report):
    v8 = run_engine([options.node], cases, folder, "console.log")
    spidermonkey = run_engine([str(options.spidermonkey)], cases, folder, "print")
    runtime = run_worker(options, cases)
    agreed = deviations = 0
    entries = [0]
    approximations = report_approximations
    for index, case in enumerate(cases):
        a, b, c = v8[index], spidermonkey[index], runtime[index]
        if a != b:
            # List-valued results compare element by element, so one disagreement does not hide the rest.
            if a.startswith("[") and b.startswith("[") and c.startswith("["):
                left, middle, right = (json.loads(x) if x.startswith('["') or x == "[]" else None for x in (a, b, c))
                if left is not None and middle is not None and right is not None:
                    common = set(left) & set(middle)
                    missing = sorted(common - set(right))
                    # A runtime entry counts only for an item both references also report, so features one
                    # reference lacks, such as Math.sumPrecise in these builds, are not deviations.
                    shared = {x.split(" ", 1)[0] for x in left} & {x.split(" ", 1)[0] for x in middle}
                    extra = sorted(x for x in (set(right) - set(left)) - set(middle) if x.split(" ", 1)[0] in shared)
                    entries[0] += len(common)
                    choice = next((reason for test, reason in INTL_DATA_CHOICES if test(case, a, c)), None) \
                        if name == "intl" else None
                    if (missing or extra) and choice:
                        approximations.append(f"{name} {index}: implementation-defined data or choice. {choice}\n"
                                              f"  {case[:200]}\n  missing {missing[:20]}\n  extra {extra[:20]}")
                    elif missing or extra:
                        deviations += 1
                        report.append(f"{name} {index}: {case[:200]}\n  missing {missing[:20]}\n  extra {extra[:20]}")
                    agreed += 1
            continue
        agreed += 1
        known = next((reason for fragment, reason in REFERENCE_DEVIATIONS.items() if fragment in case), None)
        choice = next((reason for test, reason in INTL_DATA_CHOICES if test(case, a, c)), None) if name == "intl" else None
        if a != c and choice:
            approximations.append(f"{name} {index}: implementation-defined data or choice. {choice}\n  {case[:200]}\n"
                                  f"  V8 and SpiderMonkey {a[:200]}\n  runtime {c[:200]}")
        elif a != c and known:
            approximations.append(f"{name} {index}: follows the specification where both references differ. {known}")
        elif a != c and " ** " in case and (ulps(a, c) or 99) <= 2:
            # Number::exponentiate is implementation-approximated; the runtime rounds correctly where these
            # reference builds multiply repeatedly.
            approximations.append(f"{name} {index}: {case[:120]} references {a} runtime {c}")
        elif a != c:
            deviations += 1
            report.append(f"{name} {index}: {case[:300]}\n  V8 and SpiderMonkey {a[:300]}\n  runtime {c[:300]}")
    print(f"{name}: {len(cases)} cases, {agreed} compared, {deviations} deviations"
          + (f", {entries[0]} list entries on which both references agree" if entries[0] else ""), flush=True)
    return agreed, deviations


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True)
    parser.add_argument("--node", default="node")
    parser.add_argument("--spidermonkey", type=Path, required=True)
    parser.add_argument("--seed", type=int, default=1)
    parser.add_argument("--numbers", type=int, default=2000, help="Random numeric values")
    parser.add_argument("--groups", default="numeric,unicode,order,intl")
    parser.add_argument("--report", type=Path)
    options = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="backslashreplace")
    rng = random.Random(options.seed)
    groups = {"numeric": lambda: numeric_cases(rng, options.numbers),
              "unicode": lambda: unicode_cases(0, 0x110000), "order": lambda: order_cases() + snippet_cases(), "intl": lambda: intl_cases(rng)}
    report, totals = [], [0, 0]
    with tempfile.TemporaryDirectory() as folder:
        for name in options.groups.split(","):
            agreed, deviations = compare(name, groups[name](), options, folder, report)
            totals[0] += agreed
            totals[1] += deviations
    print("\n".join(report))
    summary = (f"{len(report_approximations)} permitted differences: implementation-approximated results within"
               f" 2 ulps, implementation-defined Intl data or choices, or cases where both references depart from"
               f" the specification\n"
               f"{totals[0]} cases compared, {totals[1]} deviations")
    print(summary)
    if options.report:
        options.report.write_text("\n".join(report + report_approximations) + "\n" + summary + "\n", encoding="utf-8")
    sys.exit(1 if totals[1] else 0)


if __name__ == "__main__":
    main()
