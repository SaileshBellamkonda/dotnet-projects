// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests that the text operators and the conversions of texts pay for the characters they handle, keep to the text limit and bound the output of <c>replace</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextLimitTests
{
	private const int LONG = 10_000;

	private static JsonNode? Json(string json)
		=> JsonNode.Parse(json);

	private static JsonObject Texts(int length)
		=> new() { ["t"] = new string('x', length), ["u"] = new string('x', length) };

	private static JsonLogicEngine Small()
		=> new(options: new() { MaxWork = 100 });

	/// <summary>
	/// Gets rules that handle the characters of the text <c>t</c> without an operator that has a charge of its own for them.
	/// </summary>
	public static TheoryData<string> TextRules => new()
	{
		"""{ "~=": [{ "var": "t" }, "y"] }""",
		"""{ "toUpperCase": [{ "var": "t" }] }""",
		"""{ "extract": [{ "var": "t" }, "y"] }""",
		"""{ "extractAll": [{ "var": "t" }, "y"] }""",
		"""{ "replace": [{ "var": "t" }, "y", "z"] }""",
		"""{ "includeLines": [{ "var": "t" }, "contains", "y"] }""",
		"""{ "excludeLines": [{ "var": "t" }, "contains", "y"] }""",
		"""{ "substr": [{ "var": "t" }, 1] }""",
		"""{ "in": ["y", { "var": "t" }] }""",
		"""{ "==": [{ "var": "t" }, { "var": "u" }] }""",
		"""{ "<": [{ "var": "t" }, { "var": "u" }] }""",
		"""{ "+": [{ "var": "t" }, 1] }""",
	};

	[Theory]
	[MemberData(nameof(TextRules))]
	public void Evaluate_ShouldPayForTheCharactersOfAText(string rule)
	{
		JsonLogicRule parsed = Small().Parse(rule);

		Assert.Throws<JsonLogicException>(() => parsed.Evaluate(Texts(LONG)));
		_ = parsed.Evaluate(Texts(5));
	}

	[Fact]
	public void Evaluate_ShouldPayForTheCharactersOfATextBeforeItMaterialisesTheMatches()
	{
		JsonLogicRule rule = Small().Parse("""{ "extractAll": [{ "var": "t" }, "x"] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(Texts(LONG)));
	}

	[Theory]
	[InlineData("""{ "~=": [{ "var": "t" }, "x"] }""")]
	[InlineData("""{ "toUpperCase": [{ "var": "t" }] }""")]
	public void Evaluate_ShouldRefuseATextLongerThanTheTextLimit(string rule)
	{
		JsonLogicRule parsed = new JsonLogicEngine(options: new() { MaxWork = int.MaxValue }).Parse(rule);

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => parsed.Evaluate(Texts(JsonLogicTextTransforms.MAX_TEXT_LENGTH + 1)));

		Assert.Contains("characters long", exception.Message, StringComparison.Ordinal);
		_ = parsed.Evaluate(Texts(JsonLogicTextTransforms.MAX_TEXT_LENGTH));
	}

	[Fact]
	public void Replace_ShouldRefuseAnOutputLongerThanTheTextLimit()
	{
		JsonLogicRule rule = new JsonLogicEngine(options: new() { MaxWork = int.MaxValue }).Parse("""{ "replace": [{ "var": "t" }, "x", "yyyyyyyyyy"] }""");

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(Texts(110_000)));

		Assert.Contains("longer", exception.Message, StringComparison.Ordinal);
		Assert.Equal(10 * 40_000, rule.Evaluate(Texts(40_000))?.GetValue<string>().Length);
	}

	[Fact]
	public void Replace_ShouldRefuseAHugeExpansionBeforeItBuildsIt()
	{
		string replacement = new('y', 1000);

		_ = Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Replace(new string('x', 200_000), "x", replacement));
		_ = Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Replace(new string('x', 600_000), ".*", "$&$&"));
		Assert.Equal(new string('y', 1000), JsonLogicTextTransforms.Replace("x", "x", replacement));
	}

	[Fact]
	public void Replace_ShouldKeepAReplacementThatShrinksTheText()
	{
		string text = new('x', 250_000);

		Assert.Equal(string.Empty, JsonLogicTextTransforms.Replace(text, "x", string.Empty));
		Assert.Equal(text, JsonLogicTextTransforms.Replace(text, "x", "$&"));
	}
}
