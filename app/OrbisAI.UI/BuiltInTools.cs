using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OrbisAI.UI
{
    internal enum BuiltInToolKind
    {
        Calculator,
        Summarize,
        Translate,
        WritingAssistant,
        CodeExplanation
    }

    internal sealed class ToolPromptMessage
    {
        public string Role;
        public string Content;
    }

    // All tools are local. The calculator is deterministic and never calls the model.
    // Model-assisted tools return bounded prompt messages for the already-loaded model.
    internal static class BuiltInToolService
    {
        public const int MaximumInputCharacters = 4096;
        private const int MaximumExpressionCharacters = 512;

        public static bool RequiresModel(BuiltInToolKind tool)
        {
            return tool != BuiltInToolKind.Calculator;
        }

        public static bool TryCalculate(string expression, out string result, out string error)
        {
            result = null;
            error = null;
            string input = expression == null ? string.Empty : expression.Trim();
            if (input.Length == 0)
            {
                error = "Enter an arithmetic expression.";
                return false;
            }
            if (input.Length > MaximumExpressionCharacters)
            {
                error = "Calculator input is limited to " + MaximumExpressionCharacters + " characters.";
                return false;
            }

            try
            {
                ExpressionParser parser = new ExpressionParser(input);
                double value = parser.Parse();
                if (double.IsNaN(value) || double.IsInfinity(value))
                    throw new FormatException("The result is outside the supported numeric range.");
                result = value.ToString("G15", CultureInfo.InvariantCulture);
                return true;
            }
            catch (FormatException parseError)
            {
                error = parseError.Message;
                return false;
            }
            catch (OverflowException)
            {
                error = "The result is outside the supported numeric range.";
                return false;
            }
        }

        public static IList<ToolPromptMessage> BuildPrompt(
            BuiltInToolKind tool, string input, string targetLanguage, out string error)
        {
            error = null;
            string text = input == null ? string.Empty : input.Trim();
            if (text.Length == 0)
            {
                error = "Enter text for this tool.";
                return null;
            }
            if (text.Length > MaximumInputCharacters)
            {
                error = "Tool input is limited to " + MaximumInputCharacters + " characters.";
                return null;
            }
            if (!IsValidNativeText(text))
            {
                error = "Tool input must contain valid Unicode text and cannot contain NUL characters.";
                return null;
            }
            if (!RequiresModel(tool))
            {
                error = "Calculator does not require a language model.";
                return null;
            }

            string instruction;
            string userText = text;
            switch (tool)
            {
                case BuiltInToolKind.Summarize:
                    instruction = "Summarize only the supplied text. Preserve important facts, names, numbers and uncertainty. Do not add facts that are not present. Use concise, readable bullet points.";
                    userText = "Summarize this text:\n\n" + text;
                    break;
                case BuiltInToolKind.Translate:
                    string language = (targetLanguage ?? string.Empty).Trim();
                    if (language.Length == 0 || language.Length > 48)
                    {
                        error = "Enter a target language (up to 48 characters).";
                        return null;
                    }
                    if (!IsValidNativeText(language))
                    {
                        error = "Target language must contain valid Unicode text and cannot contain NUL characters.";
                        return null;
                    }
                    instruction = "Translate the supplied text into the requested target language. Preserve meaning, names, numbers and formatting. If a phrase is ambiguous, note that briefly instead of inventing meaning.";
                    userText = "Target language: " + language + "\n\nText to translate:\n" + text;
                    break;
                case BuiltInToolKind.WritingAssistant:
                    instruction = "Help improve the supplied writing while preserving the author's intent and factual claims. Do not invent details. Return the revised text first, followed by a short note describing meaningful changes.";
                    userText = "Improve this writing:\n\n" + text;
                    break;
                case BuiltInToolKind.CodeExplanation:
                    instruction = "Explain the supplied code for a learner. Describe its purpose, important control flow and likely issues. Never execute the code, claim it was executed, or suggest that unknown code is safe to run. Identify uncertainty when context is missing.";
                    userText = "Explain this code without executing it:\n\n" + text;
                    break;
                default:
                    error = "This tool is not supported.";
                    return null;
            }

            return new List<ToolPromptMessage>
            {
                new ToolPromptMessage { Role = "system", Content = instruction },
                new ToolPromptMessage { Role = "user", Content = userText }
            };
        }

        private static bool IsValidNativeText(string value)
        {
            if (value == null || value.IndexOf('\0') >= 0)
                return false;

            try
            {
                new UTF8Encoding(false, true).GetByteCount(value);
                return true;
            }
            catch (EncoderFallbackException)
            {
                return false;
            }
        }

        private sealed class ExpressionParser
        {
            private readonly string _text;
            private int _position;
            private int _depth;

            public ExpressionParser(string text) { _text = text; }

            public double Parse()
            {
                double value = ParseAdditive();
                SkipWhitespace();
                if (_position != _text.Length)
                    throw new FormatException("Unexpected character at position " + (_position + 1) + ".");
                return value;
            }

            private double ParseAdditive()
            {
                double value = ParseMultiplicative();
                while (true)
                {
                    SkipWhitespace();
                    if (Consume('+')) value = Checked(value + ParseMultiplicative());
                    else if (Consume('-')) value = Checked(value - ParseMultiplicative());
                    else return value;
                }
            }

            private double ParseMultiplicative()
            {
                double value = ParseUnary();
                while (true)
                {
                    SkipWhitespace();
                    if (Consume('*')) value = Checked(value * ParseUnary());
                    else if (Consume('/'))
                    {
                        double divisor = ParseUnary();
                        if (divisor == 0.0) throw new FormatException("Division by zero is not allowed.");
                        value = Checked(value / divisor);
                    }
                    else if (Consume('%'))
                    {
                        double divisor = ParseUnary();
                        if (divisor == 0.0) throw new FormatException("Remainder by zero is not allowed.");
                        value = Checked(value % divisor);
                    }
                    else return value;
                }
            }

            private double ParseUnary()
            {
                SkipWhitespace();
                Enter();
                try
                {
                    if (Consume('+')) return ParseUnary();
                    if (Consume('-')) return Checked(-ParseUnary());
                    return ParsePower();
                }
                finally { Exit(); }
            }

            private double ParsePower()
            {
                double value = ParsePrimary();
                SkipWhitespace();
                if (Consume('^')) value = Checked(Math.Pow(value, ParseUnary()));
                return value;
            }

            private double ParsePrimary()
            {
                SkipWhitespace();
                if (Consume('('))
                {
                    Enter();
                    try
                    {
                        double inner = ParseAdditive();
                        SkipWhitespace();
                        if (!Consume(')')) throw new FormatException("Missing closing parenthesis.");
                        return inner;
                    }
                    finally { Exit(); }
                }
                return ParseNumber();
            }

            private double ParseNumber()
            {
                SkipWhitespace();
                int start = _position;
                bool hasDigit = false;
                while (_position < _text.Length && char.IsDigit(_text[_position]))
                {
                    hasDigit = true;
                    _position++;
                }
                if (_position < _text.Length && _text[_position] == '.')
                {
                    _position++;
                    while (_position < _text.Length && char.IsDigit(_text[_position]))
                    {
                        hasDigit = true;
                        _position++;
                    }
                }
                if (!hasDigit)
                    throw new FormatException("Expected a number or opening parenthesis at position " + (_position + 1) + ".");
                if (_position < _text.Length && (_text[_position] == 'e' || _text[_position] == 'E'))
                {
                    int exponentStart = _position++;
                    if (_position < _text.Length && (_text[_position] == '+' || _text[_position] == '-'))
                        _position++;
                    int digitsStart = _position;
                    while (_position < _text.Length && char.IsDigit(_text[_position]))
                        _position++;
                    if (digitsStart == _position)
                    {
                        _position = exponentStart;
                        throw new FormatException("The numeric exponent is incomplete.");
                    }
                }

                double value;
                if (!double.TryParse(_text.Substring(start, _position - start),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    throw new FormatException("The number is invalid.");
                return Checked(value);
            }

            private static double Checked(double value)
            {
                if (double.IsNaN(value) || double.IsInfinity(value))
                    throw new FormatException("The result is outside the supported numeric range.");
                return value;
            }

            private void SkipWhitespace()
            {
                while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
                    _position++;
            }

            private bool Consume(char value)
            {
                if (_position >= _text.Length || _text[_position] != value)
                    return false;
                _position++;
                return true;
            }

            private void Enter()
            {
                _depth++;
                if (_depth > 64)
                    throw new FormatException("Calculator expression nesting is too deep.");
            }

            private void Exit() { _depth--; }
        }
    }
}
