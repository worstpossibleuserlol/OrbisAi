using System;
using System.Collections.Generic;
using OrbisAI.UI;

namespace OrbisAI.Storage.Tests
{
    internal static class BuiltInToolTests
    {
        private static int _assertions;

        private static void Assert(bool condition, string message)
        {
            _assertions++;
            if (!condition) throw new InvalidOperationException("Assertion failed: " + message);
        }

        public static void Run()
        {
            string result, error;
            Assert(BuiltInToolService.TryCalculate("2 + 3 * (4 - 1)", out result, out error) &&
                result == "11", "calculator respects operator precedence and parentheses");
            Assert(BuiltInToolService.TryCalculate("2^3^2", out result, out error) &&
                result == "512", "calculator exponentiation is right associative");
            Assert(BuiltInToolService.TryCalculate("-2^2", out result, out error) &&
                result == "-4", "unary minus binds after exponentiation");
            Assert(BuiltInToolService.TryCalculate("7 % 4", out result, out error) &&
                result == "3", "calculator remainder");
            Assert(!BuiltInToolService.TryCalculate("1 / 0", out result, out error) &&
                error.IndexOf("zero", StringComparison.OrdinalIgnoreCase) >= 0,
                "calculator rejects division by zero");
            Assert(!BuiltInToolService.TryCalculate("1 +", out result, out error),
                "calculator rejects incomplete expressions");
            Assert(!BuiltInToolService.TryCalculate("2^100000", out result, out error),
                "calculator rejects non-finite overflow");
            Assert(!BuiltInToolService.TryCalculate(new string('1', 513), out result, out error),
                "calculator enforces expression length");

            IList<ToolPromptMessage> prompt = BuiltInToolService.BuildPrompt(
                BuiltInToolKind.Summarize, "A source paragraph.", null, out error);
            Assert(prompt != null && prompt.Count == 2 && prompt[0].Role == "system" &&
                prompt[1].Role == "user", "summarizer builds explicit local chat messages");
            prompt = BuiltInToolService.BuildPrompt(
                BuiltInToolKind.Translate, "Hello", "Indonesian", out error);
            Assert(prompt != null && prompt[1].Content.Contains("Indonesian"),
                "translator requires and includes a target language");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.Translate,
                "Hello", null, out error) == null, "translator rejects missing target language");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.CodeExplanation,
                "print(1)", null, out error)[0].Content.Contains("Never execute"),
                "code explanation explicitly forbids execution");
            const string formattedCode = "\n    int answer = 42;\n        return answer;\n";
            prompt = BuiltInToolService.BuildPrompt(
                BuiltInToolKind.CodeExplanation, formattedCode, null, out error);
            Assert(prompt != null && prompt[1].Content.EndsWith(formattedCode, StringComparison.Ordinal),
                "code explanation preserves leading indentation and trailing line breaks");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.Summarize,
                new string('x', BuiltInToolService.MaximumInputCharacters + 1), null, out error) == null,
                "model-assisted tool enforces input size");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.Summarize,
                "before" + '\0' + "after", null, out error) == null &&
                error.IndexOf("NUL", StringComparison.OrdinalIgnoreCase) >= 0,
                "model-assisted tool rejects embedded NUL before native string marshaling");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.WritingAssistant,
                "invalid " + (char)0xD800, null, out error) == null &&
                error.IndexOf("Unicode", StringComparison.OrdinalIgnoreCase) >= 0,
                "model-assisted tool rejects malformed UTF-16 before UTF-8 conversion");
            Assert(BuiltInToolService.BuildPrompt(BuiltInToolKind.Translate,
                "Hello", "English" + '\0' + "French", out error) == null &&
                error.IndexOf("NUL", StringComparison.OrdinalIgnoreCase) >= 0,
                "translator rejects NUL in the target language");
            Assert(!BuiltInToolService.RequiresModel(BuiltInToolKind.Calculator) &&
                BuiltInToolService.RequiresModel(BuiltInToolKind.WritingAssistant),
                "calculator is deterministic and writing assistant uses the local model");

            ToolResultState toolResult = new ToolResultState();
            const string originalToolOutput = "A long tool result must stay intact when it is wrapped for the TV display.";
            toolResult.Set(originalToolOutput);
            string wrappedToolOutput = toolResult.GetDisplayText(12);
            Assert(wrappedToolOutput.Contains("\n"),
                "long tool output is wrapped for its result panel");
            Assert(toolResult.GetPromptText() == originalToolOutput,
                "Use Result retains the exact unwrapped tool output");
            toolResult.Set("  11  ");
            Assert(toolResult.GetPromptText() == "  11  ",
                "transferring a tool result preserves its exact outer whitespace");

            const string codeResult = "\n    int answer = 42;\n        return answer;\n";
            toolResult.Set(codeResult);
            Assert(toolResult.GetPromptText() == codeResult,
                "transferring a tool result preserves code indentation and surrounding line breaks");

            toolResult.Set("  \t  ");
            Assert(toolResult.GetPromptText() == string.Empty,
                "whitespace-only tool output is not offered as a chat prompt");
            toolResult.Clear();
            Assert(toolResult.GetPromptText() == string.Empty &&
                toolResult.GetDisplayText(12) == "No result.",
                "clearing a tool result clears both transfer and display state");

            Console.WriteLine("Built-in tool tests passed (" + _assertions + " assertions).");
        }
    }
}
