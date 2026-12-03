using System.Runtime.CompilerServices;

namespace Mellow.EcmaScript.Syntax;

internal sealed partial class RegexPattern
{
    private const string ClassSetPunctuators = "&-!#%,:;<=>@\u0060~";
    private const string ClassSetSyntax = "()[]{}/-\\|";
    private const string ReservedDoublePunctuators = "&!#$%*+,.:;<=>?@^\u0060~";

    private bool ReadCharacterClass(int beginning)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        bool negated = Consume('^');
        bool containsStrings = false;
        if (Peek() != ']')
        {
            if (unicodeSets) containsStrings = ReadClassSetExpression();
            else ReadClassicClass();
        }
        Require(']', "Unterminated regular expression character class");
        if (negated && containsStrings)
            throw Error("A negated character class cannot contain strings", beginning);
        return containsStrings;
    }

    private void ReadClassicClass()
    {
        while (offset < end && Peek() != ']')
        {
            ClassElement first = ReadClassicClassAtom();
            if (Peek() != '-' || Peek(1) == ']') continue;
            int range = offset++;
            ClassElement last = ReadClassicClassAtom();
            if (unicode || first.IsCharacter && last.IsCharacter) ValidateRange(first, last, range);
        }
    }

    private ClassElement ReadClassicClassAtom()
    {
        if (offset == end || Peek() == ']') throw Error("Expected regular expression class atom", offset);
        int beginning = offset;
        return Consume('\\') ? ReadEscape(inClass: true, beginning) : new(ReadCodePoint(unicode));
    }

    private bool ReadClassSetExpression()
    {
        ClassElement first = ReadClassSetOperand();
        char operation = Peek();
        if (operation is '&' or '-' && Peek(1) == operation)
        {
            bool containsStrings = first.MayContainStrings;
            do
            {
                offset += 2;
                ClassElement next = ReadClassSetOperand();
                if (operation == '&') containsStrings &= next.MayContainStrings;
            }
            while (Peek() == operation && Peek(1) == operation);
            return containsStrings;
        }

        bool unionContainsStrings = ReadClassSetUnionElement(first);
        while (offset < end && Peek() != ']')
            unionContainsStrings |= ReadClassSetUnionElement(ReadClassSetOperand());
        return unionContainsStrings;
    }

    private bool ReadClassSetUnionElement(ClassElement first)
    {
        if (Peek() == '-')
        {
            int range = offset++;
            ValidateRange(first, ReadClassSetOperand(), range);
        }
        return first.MayContainStrings;
    }

    private ClassElement ReadClassSetOperand()
    {
        int beginning = offset;
        if (Consume('[')) return new(-1, ReadCharacterClass(beginning));
        if (Consume('\\')) return ReadEscape(inClass: true, beginning);
        return ReadUnescapedClassSetCharacter();
    }

    private ClassElement ReadUnescapedClassSetCharacter()
    {
        char next = Peek();
        if (offset == end || ClassSetSyntax.Contains(next) ||
            (Peek(1) == next && ReservedDoublePunctuators.Contains(next)))
            throw Error("Invalid character in Unicode class set", offset);
        return new(ReadCodePoint(combineSurrogates: true));
    }

    private bool ReadClassStringDisjunction()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Require('{', "Expected '{' before class strings");
        bool containsStrings = false;
        do
        {
            int count = 0;
            while (offset < end && Peek() is not ('|' or '}'))
            {
                int beginning = offset;
                ClassElement item = Consume('\\') ? ReadEscape(inClass: true, beginning) : ReadUnescapedClassSetCharacter();
                if (!item.IsCharacter) throw Error("Only characters are allowed in a class string", beginning);
                count++;
            }
            containsStrings |= count != 1;
        }
        while (Consume('|'));
        Require('}', "Unterminated regular expression class string");
        return containsStrings;
    }

    private void ValidateRange(ClassElement first, ClassElement last, int range)
    {
        if (!first.IsCharacter || !last.IsCharacter)
            throw Error("Regular expression range endpoints must be characters", range);
        if (first.Character > last.Character) throw Error("Regular expression character range is reversed", range);
    }

    private ClassElement ReadPropertyEscape(bool negated, int beginning)
    {
        Require('{', "Expected '{' before Unicode property");
        int nameStart = offset;
        while (IsPropertyCharacter(Peek())) offset++;
        ReadOnlySpan<char> name = source.Text.AsSpan(nameStart, offset - nameStart);
        ReadOnlySpan<char> value = default;
        bool explicitName = Consume('=');
        if (explicitName)
        {
            int valueStart = offset;
            while (IsPropertyCharacter(Peek())) offset++;
            value = source.Text.AsSpan(valueStart, offset - valueStart);
        }
        Require('}', "Unterminated or invalid Unicode property escape");

        bool containsStrings = !explicitName && RegexUnicodeProperties.IsStringProperty(name);
        bool valid = explicitName ? RegexUnicodeProperties.IsPropertyValue(name, value)
            : containsStrings ? unicodeSets && !negated : RegexUnicodeProperties.IsLoneCharacterProperty(name);
        if (!valid) throw Error("Invalid Unicode property escape", beginning);
        return new(-1, containsStrings);
    }

    private static bool IsPropertyCharacter(char value) => char.IsAsciiLetterOrDigit(value) || value == '_';
}
