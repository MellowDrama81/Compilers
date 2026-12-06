"""Map every clause of the target editions to its implementation, evidence and status.

Reads the pinned specification snapshots, the Test262 checkout and the two gate reports, and writes clause-map.json
and clause-map.md. Test262 evidence for a clause comes from the tests whose esid names the clause or an element
inside it, or, for tests without a usable esid, from the built-in their path names.

    python Mellow.EcmaScript.Test262/map_clauses.py --suite artifacts/test262 \
        --specifications artifacts/conformance-specifications \
        --runtime artifacts/test262-conformance-parser-runtime --syntax artifacts/test262-conformance-parser-syntax \
        --worker Mellow.EcmaScript.Test262/bin/Release/net10.0/Mellow.EcmaScript.Test262.dll \
        --output Mellow.EcmaScript.Test262

Clauses that no Test262 file names get evidence from clause_checks.js, which this script runs in the standards
runtime, from the abstract operations that tested clauses call, or from a reviewed note in REVIEWED.
"""
import argparse
import json
import re
import subprocess
from collections import Counter, defaultdict
from html.parser import HTMLParser
from pathlib import Path

HERE = Path(__file__).resolve().parent
RUNTIME = "../Mellow.EcmaScript/"
SNAPSHOTS = {"ECMA-262": "262-17.0.html", "ECMA-402": "402-13.0.html"}
PUBLISHED = {"ECMA-262": "https://tc39.es/ecma262/2026/", "ECMA-402": "https://tc39.es/ecma402/2026/"}

# Clauses that describe the documents rather than require behavior. Descendants inherit the classification.
INFORMATIVE = {
    "ECMA-262": {"sec-scope", "sec-normative-references", "sec-overview", "sec-notational-conventions",
                 "sec-grammar-summary", "sec-strict-mode-of-ecmascript", "sec-host-layering-points",
                 "sec-corrections-and-clarifications-in-ecmascript-2015-with-possible-compatibility-impact",
                 "sec-additions-and-changes-that-introduce-incompatibilities-with-prior-editions", "sec-bibliography",
                 "sec-colophon", "sec-copyright-and-software-license", "sec-ecmascript-standard-built-in-objects",
                 "sec-shared-memory-guidelines"},
    "ECMA-402": {"scope", "normative-references", "overview", "conventions", "annex-implementation-dependent-behaviour",
                 "annex-incompatibilities", "sec-colophon", "sec-copyright-and-software-license", "requirements"},
}
# Clauses that state the conformance rules themselves. The host profile record answers each of them.
PROFILE = {"ECMA-262": {"sec-conformance", "sec-error-handling-and-language-extensions",
                        "sec-web-compat-host-make-job-callback", "sec-web-compat-host-ensure-can-add-private-field"},
           "ECMA-402": {"conformance"}}
# Clauses reviewed by reading, because script cannot observe them, with the reason and any supporting Test262 folder.
REVIEWED = {
    "sec-object-environment-records-createimmutablebinding-n-s": ("The specification never uses this method.", None),
    "sec-object-environment-records-getthisbinding": ("The specification never uses this method.", None),
    "sec-module-environment-records-deletebinding-n": (
        "The specification never uses this method: an early error rejects delete of a module binding.",
        "test/language/module-code/"),
    "sec-non-ecmascript-functions": (
        "Built-in functions are host code. Script cannot tell them from ECMAScript functions except through the "
        "observable properties the specification gives each.", None),
    "sec-properties-of-async-from-sync-iterator-instances": (
        "Async-from-Sync Iterator instances are never exposed to script. Their behaviour is tested through for await "
        "over synchronous iterables.", "test/language/statements/for-await-of/"),
    "sec-example-cyclic-module-record-graphs": ("A worked example of the module algorithms, with no requirement of its own.",
                                                "test/language/module-code/"),
    "sec-module-semantics-runtime-semantics-evaluation": ("Module bodies run through the module tests.",
                                                          "test/language/module-code/"),
    "sec-imports-static-semantics-early-errors": ("Duplicate and invalid import bindings are negative module-code tests.",
                                                  "test/language/module-code/"),
    "sec-resizable-arraybuffer-guidelines": ("Recommendations for programmers and implementers, not requirements.", None),
    "sec-growable-sharedarraybuffer-guidelines": ("Recommendations for programmers and implementers, not requirements.", None),
    "sec-forward-progress": (
        "Each agent runs on its own thread and a blocked agent waits on a monitor, so unblocked agents always progress.",
        "test/built-ins/Atomics/"),
    "sec-weakref-processing-model": ("The event loop clears kept objects at job boundaries; see the host profile record.",
                                     "test/built-ins/WeakRef/"),
    "sec-weakref-invariants": ("Weak targets stay alive while kept or strongly reachable; see the host profile record.",
                               "test/built-ins/FinalizationRegistry/"),
    "sec-abstract-operations-for-the-memory-model": ("Shared memory uses .NET interlocked and volatile operations.",
                                                     "test/built-ins/Atomics/"),
    "sec-composewriteeventbytes": ("Shared memory uses .NET interlocked and volatile operations.", "test/built-ins/Atomics/"),
    "sec-valueofreadevent": ("Shared memory uses .NET interlocked and volatile operations.", "test/built-ins/Atomics/"),
    "sec-properties-of-valid-executions": ("Atomics use sequentially consistent .NET interlocked operations.",
                                           "test/built-ins/Atomics/"),
    "sec-valid-chosen-reads": ("Reads observe a single write per byte through .NET memory.", "test/built-ins/Atomics/"),
    "sec-coherent-reads": ("Each byte has one location in .NET memory, so reads are coherent.", "test/built-ins/Atomics/"),
    "sec-tear-free-aligned-reads": ("Aligned accesses up to 8 bytes use single .NET reads and writes.",
                                    "test/built-ins/Atomics/"),
    "sec-memory-order": ("Atomics use sequentially consistent .NET interlocked operations.", "test/built-ins/Atomics/"),
    "sec-valid-executions": ("Atomics use sequentially consistent .NET interlocked operations.", "test/built-ins/Atomics/"),
    "sec-lexical-environment-and-environment-record-specification-types": (
        "A specification type for name resolution. Runtime/EnvironmentRecord.cs implements it, and clause 9.1 defines "
        "its methods, which Test262 exercises.", "test/language/"),
    "sec-races": ("Definitions used by the memory model.", None),
    "sec-data-races": ("Definitions used by the memory model.", None),
    "sec-data-race-freedom": ("Data-race-free programs see sequentially consistent results because Atomics are "
                              "sequentially consistent.", "test/built-ins/Atomics/"),
}

# The runtime files that implement each clause. A clause uses the entry of its nearest listed ancestor.
IMPLEMENTATION = {
    "sec-conformance": ["../Mellow.EcmaScript.Test262/conformance.md#standalone-host-profile"],
    "sec-ecmascript-language-types": ["Values/", "Operators/Operations.cs"],
    "sec-ecmascript-specification-types": ["Runtime/Reference.cs", "Values/PropertyDescriptor.cs", "Runtime/Statements.cs"],
    "sec-type-conversion": ["Operators/Conversions.cs", "Operators/Operations.cs"],
    "sec-testing-and-comparison-operations": ["Operators/Operations.cs", "Values/ObjectOperations.cs"],
    "sec-operations-on-objects": ["Values/ObjectOperations.cs", "Values/CallOperations.cs"],
    "sec-operations-on-iterator-objects": ["Runtime/IteratorRecord.cs"],
    "sec-syntax-directed-operations": ["Syntax/", "Runtime/"],
    "sec-environment-records": ["Runtime/EnvironmentRecord.cs", "Runtime/Bindings.cs"],
    "sec-privateenvironment-records": ["Runtime/Classes.cs", "Private.cs"],
    "sec-code-realms": ["Values/Realm.cs", "EcmaScriptRuntime.cs"],
    "sec-execution-contexts": ["Runtime/ScriptOrModule.cs", "CallStack.cs", "Runtime/Functions.cs"],
    "sec-jobs": ["Coroutines/EventLoop.cs", "Values/PromiseValue.cs"],
    "sec-agents": ["Builtins/AtomicsMethods.cs", "Builtins/SharedBufferMemory.cs", "Coroutines/EventLoop.cs"],
    "sec-agent-clusters": ["Builtins/AtomicsMethods.cs", "Builtins/SharedBufferMemory.cs"],
    "sec-forward-progress": ["Builtins/AtomicsMethods.cs"],
    "sec-weakref-processing-model": ["Builtins/WebMethods.cs", "Values/WeakCollections.cs", "Coroutines/EventLoop.cs"],
    "sec-clear-kept-objects": ["Builtins/WebMethods.cs", "Coroutines/EventLoop.cs"],
    "sec-addtokeptobjects": ["Builtins/WebMethods.cs"],
    "sec-cleanup-finalization-registry": ["Builtins/WebMethods.cs"],
    "sec-canbeheldweakly": ["Values/WeakCollections.cs"],
    "sec-ordinary-object-internal-methods-and-internal-slots": ["Values/ObjectOperations.cs", "Values/ObjectValue.cs"],
    "sec-ecmascript-function-objects": ["Runtime/Functions.cs", "Values/FunctionValue.cs"],
    "sec-built-in-function-objects": ["Values/NativeFunction.cs"],
    "sec-built-in-exotic-object-internal-methods-and-slots": ["Values/ListValue.Exotic.cs", "Values/ArgumentsObject.cs",
                                                             "Values/NamespaceValue.cs", "Builtins/TypedArrayMethods.cs"],
    "sec-proxy-object-internal-methods-and-internal-slots": ["Values/ProxyValue.cs"],
    "sec-ecmascript-language-source-code": ["Syntax/SourceText.cs", "Syntax/ParseGoals.cs"],
    "sec-ecmascript-language-lexical-grammar": ["Syntax/EcmaLexicalGrammar.cs", "Syntax/EcmaLexicalGrammar.Literals.cs",
                                               "Syntax/EcmaLexicalGrammar.Punctuators.cs"],
    "sec-ecmascript-language-expressions": ["Syntax/ExpressionSyntax.cs", "Syntax/OperatorSyntax.cs",
                                           "Runtime/Expressions.cs"],
    "sec-ecmascript-language-statements-and-declarations": ["Syntax/StatementSyntax.cs", "Syntax/DeclarationSyntax.cs",
                                                           "Runtime/Statements.cs"],
    "sec-ecmascript-language-functions-and-classes": ["Syntax/FunctionSyntax.cs", "Syntax/ClassSyntax.cs",
                                                     "Runtime/Functions.cs", "Runtime/Classes.cs",
                                                     "Runtime/ResumableFunctions.cs"],
    "sec-ecmascript-language-scripts-and-modules": ["Syntax/ModuleSyntax.cs", "Runtime/Modules.cs",
                                                   "Runtime/ScriptOrModule.cs"],
    "sec-forbidden-extensions": ["../Mellow.EcmaScript.Test262/conformance.md#standalone-host-profile"],
    "sec-global-object": ["Builtins/Globals.cs", "Builtins/Evaluation.cs"],
    "sec-object-objects": ["Builtins/PrototypeMethods.cs", "Values/ObjectOperations.cs"],
    "sec-function-objects": ["Builtins/Evaluation.cs", "Values/BaseFunction.cs", "Values/NativeFunction.cs"],
    "sec-boolean-objects": ["Builtins/PrototypeMethods.cs", "Values/PrimitiveObject.cs"],
    "sec-symbol-objects": ["Builtins/SymbolConstructor.cs"],
    "sec-error-objects": ["Builtins/ErrorConstructor.cs", "Values/ErrorValue.cs"],
    "sec-number-objects": ["Builtins/NumberMethods.Standard.cs"],
    "sec-bigint-objects": ["Builtins/BigIntMethods.cs", "Values/BigIntValue.cs"],
    "sec-math-object": ["Builtins/StandardsMath.cs", "Builtins/Globals.cs"],
    "sec-date-objects": ["Builtins/DateMethods.cs", "Values/DateValue.cs", "Unicode/IanaTimeZones.cs"],
    "sec-string-objects": ["Builtins/StringMethods.cs", "Unicode/UnicodeText.cs"],
    "sec-regexp-regular-expression-objects": ["Builtins/StandardsRegExp.cs", "Builtins/StandardsRegExp.Protocols.cs",
                                             "Syntax/RegexPattern.cs", "Unicode/RegExpMatcher.cs",
                                             "Unicode/RegExpTranslation.cs"],
    "sec-array-objects": ["Builtins/ArrayMethods.Standard.cs", "Values/ListValue.Exotic.cs"],
    "sec-typedarray-objects": ["Builtins/TypedArrayMethods.cs", "Builtins/StandardsBinaryData.cs"],
    "sec-uint8array": ["Builtins/Uint8ArrayMethods.cs"],
    "sec-keyed-collections": ["Builtins/StandardsCollections.cs", "Values/CollectionValues.cs",
                              "Values/WeakCollections.cs"],
    "sec-arraybuffer-objects": ["Builtins/StandardsBinaryData.cs", "Builtins/BinaryData.cs"],
    "sec-sharedarraybuffer-objects": ["Builtins/StandardsBinaryData.cs", "Builtins/SharedBufferMemory.cs"],
    "sec-dataview-objects": ["Builtins/StandardsBinaryData.cs"],
    "sec-atomics-object": ["Builtins/AtomicsMethods.cs", "Builtins/SharedBufferMemory.cs"],
    "sec-json-object": ["Builtins/StandardsJson.cs"],
    "sec-managing-memory": ["Builtins/WebMethods.cs", "Values/WeakCollections.cs"],
    "sec-iteration": ["Builtins/IteratorHelpers.cs", "Builtins/StandardsIteratorConstructor.cs", "AsyncIteration.cs"],
    "sec-promise-objects": ["Builtins/PromiseMethods.cs", "Values/PromiseValue.cs", "Values/PromiseCapability.cs"],
    "sec-generatorfunction-objects": ["Values/GeneratorValue.cs", "Runtime/ResumableFunctions.cs"],
    "sec-asyncgeneratorfunction-objects": ["Values/AsyncGeneratorValue.cs", "Runtime/ResumableFunctions.cs"],
    "sec-generator-objects": ["Values/GeneratorValue.cs", "Runtime/ResumableFunctions.cs"],
    "sec-asyncgenerator-objects": ["Values/AsyncGeneratorValue.cs", "Runtime/ResumableFunctions.cs"],
    "sec-async-function-objects": ["Coroutines/AsyncFunction.cs", "Runtime/ResumableFunctions.cs"],
    "sec-reflect-object": ["Builtins/ReflectMethods.cs"],
    "sec-proxy-objects": ["Values/ProxyValue.cs"],
    "sec-module-namespace-objects": ["Values/NamespaceValue.cs"],
    "sec-memory-model": ["Builtins/SharedBufferMemory.cs", "Builtins/AtomicsMethods.cs"],
    "sec-additional-ecmascript-features-for-web-browsers": ["Builtins/StandardsRegExp.Legacy.cs",
                                                           "Runtime/LegacyBlockFunctions.cs", "Builtins/Globals.cs"],
    "locales-currencies-tz": ["Builtins/IntlLocaleId.cs", "Unicode/IntlData.cs", "Unicode/IanaTimeZones.cs"],
    "intl-object": ["Builtins/StandardsIntl.cs"],
    "locale-and-parameter-negotiation": ["Builtins/StandardsIntl.cs", "Builtins/IntlLocaleId.cs"],
    "collator-objects": ["Builtins/StandardsIntl.Collator.cs"],
    "datetimeformat-objects": ["Builtins/StandardsIntl.DateTimeFormat.cs", "Builtins/StandardsIntl.DatePatterns.cs",
                               "Builtins/EastAsianCalendar.cs"],
    "intl-displaynames-objects": ["Builtins/StandardsIntl.DisplayNames.cs"],
    "durationformat-objects": ["Builtins/StandardsIntl.DurationFormat.cs"],
    "listformat-objects": ["Builtins/StandardsIntl.ListRelative.cs"],
    "locale-objects": ["Builtins/StandardsIntl.Locale.cs"],
    "numberformat-objects": ["Builtins/StandardsIntl.NumberFormat.cs", "Builtins/StandardsIntl.Digits.cs",
                             "Builtins/IntlMathematicalValue.cs"],
    "pluralrules-objects": ["Builtins/StandardsIntl.PluralRules.cs"],
    "relativetimeformat-objects": ["Builtins/StandardsIntl.ListRelative.cs"],
    "segmenter-objects": ["Builtins/StandardsIntl.Segmenter.cs", "Unicode/UnicodeBoundaries.cs"],
    "locale-sensitive-functions": ["Builtins/StandardsIntl.Formatting.cs"],
}


# Test262 esids from earlier editions, by the clause that now holds the requirement.
ALIASES = {
    "sec-static-semantics-unicodematchproperty-p": "sec-runtime-semantics-unicodematchproperty-p",
    "prod-AsyncGeneratorPrivateMethod": "sec-class-definitions",
    "prod-GeneratorPrivateMethod": "sec-class-definitions",
    "sec-performeval-rules-in-initializer": "sec-performeval",
    "sec-privatefieldget": "sec-privateget",
    "sec-privatefieldset": "sec-privateset",
    "sec-makeindicesarray": "sec-makematchindicesindexpairarray",
    "sec-define-field": "sec-definefield",
    "sec-async-definitions": "sec-async-function-definitions",
    "sec-async-arrow-definitions": "sec-async-arrow-function-definitions",
    "postfix-increment-operator": "sec-postfix-increment-operator",
    "sec-bitwise-op": "sec-binary-bitwise-operators",
}
# Test262 folders whose files carry no usable esid, by the clause they exercise.
FOLDERS = {
    "language/statements/class": "sec-class-definitions", "language/expressions/class": "sec-class-definitions",
    "language/expressions/compound-assignment": "sec-assignment-operators",
    "language/expressions/assignment": "sec-assignment-operators",
    "language/expressions/assignmenttargettype": "sec-static-semantics-assignmenttargettype",
    "language/statements/function": "sec-function-definitions", "language/expressions/function": "sec-function-definitions",
    "language/statements/with": "sec-with-statement", "language/expressions/object": "sec-object-initializer",
    "language/statements/for-of": "sec-for-in-and-for-of-statements",
    "language/statements/for-in": "sec-for-in-and-for-of-statements",
    "language/literals/numeric": "sec-literals-numeric-literals", "language/literals/string": "sec-literals-string-literals",
    "language/statements/try": "sec-try-statement", "language/expressions/arrow-function": "sec-arrow-function-definitions",
    "language/statements/for": "sec-for-statement", "language/statements/variable": "sec-variable-statement",
    "language/statements/let": "sec-let-and-const-declarations", "language/statements/const": "sec-let-and-const-declarations",
    "language/expressions/instanceof": "sec-instanceofoperator",
    "language/expressions/greater-than": "sec-relational-operators",
    "language/expressions/greater-than-or-equal": "sec-relational-operators",
    "language/expressions/less-than": "sec-relational-operators",
    "language/expressions/less-than-or-equal": "sec-relational-operators",
    "language/expressions/template-literal": "sec-template-literals",
    "language/statements/async-function": "sec-async-function-definitions",
    "language/expressions/async-function": "sec-async-function-definitions",
    "language/expressions/equals": "sec-equality-operators", "language/expressions/does-not-equals": "sec-equality-operators",
    "language/expressions/left-shift": "sec-left-shift-operator",
    "language/expressions/right-shift": "sec-signed-right-shift-operator",
    "language/expressions/unsigned-right-shift": "sec-unsigned-right-shift-operator",
    "language/eval-code/direct": "sec-performeval", "language/eval-code/indirect": "sec-performeval",
    "language/expressions/addition": "sec-addition-operator-plus",
    "language/expressions/subtraction": "sec-subtraction-operator-minus",
    "language/expressions/multiplication": "sec-multiplicative-operators",
    "language/expressions/division": "sec-multiplicative-operators",
    "language/expressions/modulus": "sec-multiplicative-operators",
    "language/statements/switch": "sec-switch-statement", "language/expressions/call": "sec-function-calls",
    "language/statements/generators": "sec-generator-function-definitions",
    "language/expressions/generators": "sec-generator-function-definitions",
    "language/statements/if": "sec-if-statement", "language/comments/hashbang": "sec-hashbang",
    "language/expressions/postfix-increment": "sec-postfix-increment-operator",
    "language/expressions/postfix-decrement": "sec-postfix-decrement-operator",
    "language/expressions/prefix-increment": "sec-prefix-increment-operator",
    "language/expressions/prefix-decrement": "sec-prefix-decrement-operator",
    "language/statements/do-while": "sec-do-while-statement", "language/statements/while": "sec-while-statement",
    "built-ins/RegExp/property-escapes": "sec-runtime-semantics-unicodematchproperty-p",
    "language/types/reference": "sec-reference-record-specification-type",
    "language/literals/regexp": "sec-literals-regular-expression-literals",
    "language/computed-property-names": "sec-object-initializer",
    "language/computed-property-names/class": "sec-class-definitions",
    "language/expressions/bitwise-and": "sec-binary-bitwise-operators",
    "language/expressions/bitwise-or": "sec-binary-bitwise-operators",
    "language/expressions/bitwise-xor": "sec-binary-bitwise-operators",
    "language/arguments-object": "sec-arguments-exotic-objects",
    "language/expressions/strict-equals": "sec-equality-operators",
    "language/expressions/strict-does-not-equals": "sec-equality-operators",
    "language/statements/continue": "sec-continue-statement", "language/statements/break": "sec-break-statement",
    "language/statements/return": "sec-return-statement", "language/statements/block": "sec-block",
    "language/types/number": "sec-ecmascript-language-types-number-type",
    "language/types/string": "sec-ecmascript-language-types-string-type",
    "language/types/object": "sec-object-type",
    "language/expressions/async-arrow-function": "sec-async-arrow-function-definitions",
    "language/expressions/property-accessors": "sec-property-accessors",
    "language/expressions/logical-not": "sec-logical-not-operator",
    "language/expressions/logical-and": "sec-binary-logical-operators",
    "language/expressions/logical-or": "sec-binary-logical-operators",
    "language/expressions/yield": "sec-generator-function-definitions",
    "language/expressions/conditional": "sec-conditional-operator",
    "language/expressions/unary-plus": "sec-unary-plus-operator",
    "language/expressions/await": "sec-async-function-definitions",
    "language/block-scope": "sec-block",
    "language/destructuring/binding": "sec-destructuring-binding-patterns",
    "staging/sm/class": "sec-class-definitions", "staging/sm/PrivateName": "sec-class-definitions",
    "staging/sm/generators": "sec-generator-function-definitions",
}


class SpecIndex(HTMLParser):
    """Records each clause's parent and heading, the clause enclosing every id, and abstract operation links."""

    def __init__(self):
        super().__init__()
        self.stack, self.parent, self.heading, self.owner = [], {}, {}, {}
        self.defines, self.references = defaultdict(set), defaultdict(set)
        self.text = None

    def handle_starttag(self, tag, attributes):
        attributes = dict(attributes)
        anchor = attributes.get("id")
        if tag in ("emu-clause", "emu-annex"):
            self.parent[anchor] = self.stack[-1] if self.stack else None
            self.stack.append(anchor)
            if attributes.get("aoid"):
                self.defines[attributes["aoid"]].add(anchor)
        elif tag == "h1" and self.stack and self.stack[-1] not in self.heading:
            self.text = []
        if anchor and self.stack:
            self.owner.setdefault(anchor, self.stack[-1])
        if self.stack:
            reference = attributes.get("aoid") if tag == "emu-xref" else None
            if tag == "a" and attributes.get("href", "").startswith("#"):
                reference = "#" + attributes["href"][1:]
            if reference:
                self.references[self.stack[-1]].add(reference)

    def handle_data(self, data):
        if self.text is not None:
            self.text.append(data)

    def handle_endtag(self, tag):
        if tag == "h1" and self.text is not None:
            self.heading[self.stack[-1]] = " ".join("".join(self.text).split())
            self.text = None
        elif tag in ("emu-clause", "emu-annex"):
            self.stack.pop()


def read_spec(path):
    index = SpecIndex()
    index.feed(path.read_text(encoding="utf-8"))
    index.close()
    return index


def read_results(folder):
    """Per file, the variant statuses in a gate report."""
    statuses = defaultdict(Counter)
    for line in (folder / "results.jsonl").open(encoding="utf-8"):
        result = json.loads(line)
        statuses[result["file"]][result["status"]] += 1
    return statuses


PROXY_TRAPS = {
    "getPrototypeOf": "getprototypeof", "setPrototypeOf": "setprototypeof-v", "isExtensible": "isextensible",
    "preventExtensions": "preventextensions", "getOwnPropertyDescriptor": "getownproperty-p",
    "defineProperty": "defineownproperty-p-desc", "has": "hasproperty-p", "get": "get-p-receiver",
    "set": "set-p-v-receiver", "deleteProperty": "delete-p", "ownKeys": "ownpropertykeys",
    "apply": "call-thisargument-argumentslist", "construct": "construct-argumentslist-newtarget",
}
INTL = {"Collator", "DateTimeFormat", "DisplayNames", "DurationFormat", "ListFormat", "Locale", "NumberFormat",
        "PluralRules", "RelativeTimeFormat", "Segmenter", "getCanonicalLocales", "supportedValuesOf"}


def path_clause(file, headings):
    """For a built-in test without a usable esid, the clause whose heading names the property its path names,
    or failing that the clause for the built-in as a whole."""
    stem = file.rsplit("/", 1)[1].removesuffix(".js")
    # A file named after a property, such as Symbol.toStringTag.js or constructor.js, tests that property.
    parts = file.split("/")[1:-1] + ([stem] if re.fullmatch(r"(?:Symbol\.)?[A-Za-z_$][\w$]*", stem) else [])
    if parts[:2] in (["annexB", "built-ins"], ["staging", "sm"]):
        parts = parts[2:]
    elif parts[:1] in (["built-ins"], ["intl402"]):
        parts = parts[1:]
    else:
        return None
    if not parts:
        return None
    if file.split("/")[1] == "intl402" and parts[0] in INTL:
        parts.insert(0, "Intl")
    if parts[0] == "NativeErrors" and len(parts) > 1:
        parts = ["NativeError"] + parts[2:]
    if parts[0] == "Proxy" and len(parts) > 1 and parts[1] in PROXY_TRAPS:
        return "sec-proxy-object-internal-methods-and-internal-slots-" + PROXY_TRAPS[parts[1]]
    for length in range(len(parts), 0, -1):
        names = parts[:length]
        dotted = ".".join(names)
        candidates = [dotted, "get " + dotted]
        if names[-1].startswith("Symbol."):
            candidates += [prefix + ".".join(names[:-1]) + " [ %" + names[-1] + "% ]" for prefix in ("", "get ")]
        if names[0].endswith("Prototype") and names[0] != "Prototype":
            candidates.append("%" + names[0] + "%" + ("." + ".".join(names[1:]) if length > 1 else ""))
        if length == 1:
            name = names[0]
            candidates += [name + " Objects", "The " + name + " Object", "The " + name + " Constructor",
                           "The %" + name + "% Object", "Properties of the " + name + " Prototype Object"]
        for candidate in candidates:
            if candidate in headings:
                return headings[candidate]
    return None


def title_index(specs):
    """Maps each heading title, and its name before the parameter list, to the first clause with that title."""
    titles = {}
    for spec in specs.values():
        for anchor, heading in spec.heading.items():
            title = re.sub(r"^(?:[\dA-Z]+(?:\.\d+)*|Annex [A-Z] \(\w+\)) ", "", heading)
            for key in (title, re.split(r" [(\[]", title)[0], re.split(r" [(\[]", title)[0] + " ("):
                titles.setdefault(key, anchor)
    return titles
    return None


def run_clause_checks(worker, suite):
    """Runs each check in clause_checks.js in the standards runtime and returns its anchor's result."""
    source = (HERE / "clause_checks.js").read_text(encoding="utf-8")
    anchors = list(dict.fromkeys(re.findall(r'(?:clause\(|\[)"((?:sec|sup)-[^"]+)"', source)))
    requests = "".join(json.dumps({"file": "test/clause-checks.js", "source": f"var onlyClause = {json.dumps(anchor)};\n" + source,
                                   "mode": "sloppy", "includes": ["assert.js", "sta.js"], "async": False}) + "\n"
                       for anchor in anchors)
    output = subprocess.run(["dotnet", str(worker), str(suite), "--standards-runtime"], input=requests,
                            capture_output=True, text=True, encoding="utf-8", check=True).stdout
    finals = [json.loads(line) for line in output.splitlines()
              if line.startswith("{") and json.loads(line)["stage"] not in ("start-include", "start-runtime")]
    if len(finals) != len(anchors):
        raise RuntimeError(f"Expected {len(anchors)} clause check results, got {len(finals)}")
    return {anchor: "pass" if result["stage"] == "complete" else result["detail"] for anchor, result in zip(anchors, finals)}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--suite", type=Path, required=True)
    parser.add_argument("--specifications", type=Path, required=True)
    parser.add_argument("--runtime", type=Path, required=True)
    parser.add_argument("--syntax", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--worker", type=Path, required=True, help="Mellow.EcmaScript.Test262.dll, to run clause_checks.js")
    options = parser.parse_args()
    checks = run_clause_checks(options.worker, options.suite)
    failed_checks = {anchor: detail for anchor, detail in checks.items() if detail != "pass"}
    for anchor, detail in failed_checks.items():
        print(f"Clause check failed: {anchor}: {detail}")

    specs = {standard: read_spec(options.specifications / name) for standard, name in SNAPSHOTS.items()}
    owners = {}
    for standard, spec in specs.items():
        for anchor, clause in spec.owner.items():
            owners.setdefault(anchor, (standard, clause))
    headings = title_index(specs)
    folded = {anchor.lower(): owner for anchor, owner in owners.items()}
    missing = [anchor for anchor in list(ALIASES.values()) + list(FOLDERS.values()) if anchor not in owners]
    if missing:
        raise ValueError(f"Unknown clause anchors: {missing}")
    runtime, syntax = read_results(options.runtime), read_results(options.syntax)
    audited = set(re.findall(r"tc39\.es/ecma(?:262|402)/2026/[^#)\s]*#([\w%.-]+)",
                             (HERE / "conformance.md").read_text(encoding="utf-8")))

    evidence = defaultdict(lambda: {"files": 0, "runtime": Counter(), "syntax": Counter(), "examples": []})
    unresolved, unresolved_folders = Counter(), Counter()
    esids = {}
    listing = subprocess.run(["git", "-C", str(options.suite), "grep", "-I", "--no-color", "-E", r"^\s*esid:", "--", "test"],
                             capture_output=True, text=True, encoding="utf-8", check=True).stdout
    for line in listing.splitlines():
        file, _, text = line.partition(":")
        esids.setdefault(file, text.split(":", 1)[1].strip().strip("'\""))
    for file in sorted(set(runtime) | set(syntax)):
        # Files whose every variant is outside the profile, such as post-edition proposals, are not evidence.
        if not any(status != "excluded" for gate in (runtime, syntax) for status in gate.get(file, {})):
            continue
        esid = esids.get(file)
        esid = ALIASES.get(esid, esid)
        target = (owners.get(esid) or folded.get(esid.lower())) if esid else None
        folder = "/".join(file.split("/")[1:4])
        if target is None:
            for key in (folder, folder.rsplit("/", 1)[0]):
                if key in FOLDERS:
                    target = owners.get(FOLDERS[key])
                    break
        if target is None:
            anchor = path_clause(file, headings)
            target = owners.get(anchor) if anchor else None
        if target is None:
            unresolved[esid or "(no esid)"] += 1
            unresolved_folders["/".join(file.split("/")[1:4])] += 1
            continue
        record = evidence[target]
        record["files"] += 1
        record["runtime"].update(runtime.get(file, {}))
        record["syntax"].update(syntax.get(file, {}))
        if len(record["examples"]) < 3:
            record["examples"].append(file)

    clauses = {}
    for standard, spec in specs.items():
        for anchor in spec.parent:
            clauses[(standard, anchor)] = None

    def ancestors(standard, anchor):
        while anchor is not None:
            yield anchor
            anchor = specs[standard].parent[anchor]

    def status_of(standard, anchor):
        record = evidence.get((standard, anchor))
        if any(a in INFORMATIVE[standard] for a in ancestors(standard, anchor)):
            return "informative"
        if any(a in PROFILE[standard] for a in ancestors(standard, anchor)):
            return "host profile"
        if record:
            failed = record["runtime"]["fail"] + record["syntax"]["fail"]
            passed = record["runtime"]["pass"] + record["syntax"]["pass"]
            if failed:
                return "failing"
            if passed:
                return "Test262"
            return "excluded"
        return None

    for key in clauses:
        clauses[key] = status_of(*key)
        if clauses[key] is None and key[1] in checks:
            clauses[key] = "checked" if checks[key[1]] == "pass" else "failing"
        if clauses[key] is None and key[1] in REVIEWED:
            clauses[key] = "reviewed"
    # Abstract operations reached from tested or checked clauses are exercised by those tests.
    reached = {key for key, status in clauses.items() if status in ("Test262", "checked")}
    frontier = list(reached)
    callers = {}
    while frontier:
        standard, anchor = frontier.pop()
        for reference in specs[standard].references.get(anchor, ()):
            targets = ({specs[standard].owner.get(reference[1:])} if reference.startswith("#")
                       else specs[standard].defines.get(reference, set()))
            for target in targets:
                if target and (standard, target) in clauses and (standard, target) not in reached:
                    reached.add((standard, target))
                    callers[(standard, target)] = anchor
                    frontier.append((standard, target))
    for key in clauses:
        if clauses[key] is None and key in callers:
            clauses[key] = "exercised"
    for key in clauses:
        if clauses[key] is None and key[1] in audited:
            clauses[key] = "audited"
    # A clause with no evidence of its own is covered when all its subclauses are.
    kids = defaultdict(list)
    for standard, spec in specs.items():
        for child, parent in spec.parent.items():
            kids[(standard, parent)].append(child)
    changed = True
    while changed:
        changed = False
        for (standard, anchor), status in clauses.items():
            if status is not None:
                continue
            children = [clauses[(standard, child)] for child in kids[(standard, anchor)]]
            if children and all(child is not None and child != "failing" for child in children):
                clauses[(standard, anchor)] = "subclauses"
                changed = True
    for key in clauses:
        if clauses[key] is None:
            clauses[key] = "review"

    def implementation(standard, anchor):
        for candidate in ancestors(standard, anchor):
            if candidate in IMPLEMENTATION:
                return [file if file.startswith("..") else RUNTIME + file for file in IMPLEMENTATION[candidate]]
        return []

    entries = []
    for (standard, anchor), status in clauses.items():
        record = evidence.get((standard, anchor))
        entry = {"standard": standard, "anchor": anchor, "heading": specs[standard].heading.get(anchor, ""),
                 "url": PUBLISHED[standard] + "#" + anchor, "status": status,
                 "implementation": implementation(standard, anchor) if status != "informative" else []}
        if record:
            entry["test262"] = {"files": record["files"], "runtime": dict(record["runtime"]),
                                "syntax": dict(record["syntax"]), "examples": record["examples"]}
        if (standard, anchor) in callers:
            entry["exercisedFrom"] = callers[(standard, anchor)]
        if anchor in audited:
            entry["audit"] = "conformance.md"
        if anchor in checks:
            entry["clauseCheck"] = checks[anchor]
        if anchor in REVIEWED:
            note, folder = REVIEWED[anchor]
            entry["review"] = note
            if folder:
                entry["reviewTests"] = {"folder": folder, "passingVariants": sum(
                    statuses["pass"] for file, statuses in list(runtime.items()) + list(syntax.items())
                    if file.startswith(folder))}
        entries.append(entry)

    counts = Counter((entry["standard"], entry["status"]) for entry in entries)
    report = {"clauses": entries, "unresolvedTest262Esids": dict(unresolved.most_common()),
              "unresolvedTest262Folders": dict(unresolved_folders.most_common()),
              "counts": {f"{standard} {status}": count for (standard, status), count in sorted(counts.items())}}
    # One clause per line keeps the file small and its diffs readable.
    lines = ["{"] + [f"{json.dumps(key)}: {json.dumps(report[key], ensure_ascii=False)},"
                     for key in ("counts", "unresolvedTest262Esids", "unresolvedTest262Folders")]
    lines += ['"clauses": [']
    lines += [json.dumps(entry, ensure_ascii=False) + ("," if index < len(entries) - 1 else "")
              for index, entry in enumerate(entries)]
    lines += ["]", "}"]
    (options.output / "clause-map.json").write_text("\n".join(lines) + "\n", encoding="utf-8")
    write_markdown(options.output / "clause-map.md", entries, counts, unresolved)
    for (standard, status), count in sorted(counts.items()):
        print(f"{standard} {status}: {count}")
    print(f"Test262 files without a mapped clause: {sum(unresolved.values())}")


STATUS_TEXT = {
    "Test262": "Test262 tests name this clause, and every in-scope variant passes the gates.",
    "checked": "A check in clause_checks.js covers the clause and passes in the standards runtime.",
    "reviewed": "Not observable from script, or a recommendation. Reviewed, with the reason in clause-map.json.",
    "exercised": "No test names the clause, but an algorithm in a Test262-verified clause calls it.",
    "subclauses": "Every subclause has evidence.",
    "audited": "Recorded with evidence in the conformance audit.",
    "host profile": "Answered by the host profile record.",
    "informative": "Informative or descriptive text with no requirement to verify.",
    "excluded": "Only optional-feature tests name this clause, and the profile omits the feature.",
    "failing": "A gate variant or clause check for this clause fails.",
    "review": "No evidence yet. Review against the implementation.",
}


def write_markdown(path, entries, counts, unresolved):
    lines = ["# Clause map", "",
             "Generated by [map_clauses.py](map_clauses.py) from the pinned editions, Test262 revision and gate reports. "
             "[clause-map.json](clause-map.json) lists every clause with its implementation files, Test262 evidence and "
             "status.", "", "| Status | Meaning | ECMA-262 | ECMA-402 |", "| --- | --- | ---: | ---: |"]
    for status, meaning in STATUS_TEXT.items():
        lines.append(f"| {status} | {meaning} | {counts[('ECMA-262', status)]} | {counts[('ECMA-402', status)]} |")
    total = Counter(entry["standard"] for entry in entries)
    lines.append(f"| Total | | {total['ECMA-262']} | {total['ECMA-402']} |")
    lines += ["", f"{sum(unresolved.values())} in-scope Test262 files carry an esid that names no clause of the target "
              "editions and have no path that names a built-in property. They still run in the gates.", ""]
    for status in ("failing", "excluded", "review"):
        chosen = [entry for entry in entries if entry["status"] == status]
        if not chosen:
            continue
        lines += [f"## {status.capitalize()}", "", "| Clause | Implementation |", "| --- | --- |"]
        for entry in chosen:
            files = " · ".join(f"[{Path(file).name or file}]({file})" for file in entry["implementation"])
            lines.append(f"| [{entry['heading']}]({entry['url']}) | {files} |")
        lines.append("")
    path.write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    main()
