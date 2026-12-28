// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>
/// Tests of <c>Transform/Template</c>. A placeholder is <c>{{ jmespath }}</c> and nothing else is interpreted. Escaping is checked by decoding:
/// HTML character references, JSON string escapes (RFC 8259 section 7) and percent encoding (RFC 3986 section 2.1).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformTemplateTests
{
	private const string HOSTILE = "<a href='x'>\"&\\ /?#=%\r\n\té";

	private static readonly SearchValues<char> _markup = SearchValues.Create("<>\"'");
	private static readonly SearchValues<char> _urlSyntax = SearchValues.Create("&=/?# <>\"'\r\n");
	private static readonly string _hostileData = JsonSerializer.Serialize(new Dictionary<string, string> { ["v"] = HOSTILE });

	[Theory]
	[InlineData("Hello {{ user.name }}!", "Hello ann!")]
	[InlineData("{{user.name}}{{  user.name  }}", "annann")]
	[InlineData("no placeholders, {single} braces }", "no placeholders, {single} braces }")]
	[InlineData("{{ n }} {{ ok }} {{ list }}", "-2.5 true [1,{\"a\":\"b\"}]")]
	[InlineData("[{{ missing }}{{ nothing }}]", "[]")]
	[InlineData("{{ join(', ', tags) }}", "x, y")]
	public async Task Template_Placeholders_AreReplaced(string template, string expected)
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync(
			template,
			"""{"user":{"name":"ann"},"n":-2.5,"ok":true,"list":[1,{"a":"b"}],"nothing":null,"tags":["x","y"]}""").ConfigureAwait(true);

		Assert.Equal(expected, text);
	}

	[Fact]
	public async Task Template_NoEscaping_InsertsTheValueAsItIs()
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync("[{{ v }}]", _hostileData).ConfigureAwait(true);

		Assert.Equal($"[{HOSTILE}]", text);
	}

	// A value is data: a placeholder inside it is not read again.
	[Fact]
	public async Task Template_APlaceholderInAValue_IsNotEvaluated()
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync("{{ a }}", """{"a":"{{ b }}","b":"private"}""").ConfigureAwait(true);

		Assert.Equal("{{ b }}", text);
	}

	[Fact]
	public async Task Template_HtmlEscaping_LeavesNoMarkupFromAValue()
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync("<p title=\"{{ v }}\">", _hostileData, TemplateEscaping.Html).ConfigureAwait(true);

		Assert.StartsWith("<p title=\"", text, StringComparison.Ordinal);
		Assert.EndsWith("\">", text, StringComparison.Ordinal);
		string inserted = text["<p title=\"".Length..^"\">".Length];
		Assert.Equal(-1, inserted.AsSpan().IndexOfAny(_markup));
		Assert.Equal(HOSTILE, WebUtility.HtmlDecode(inserted));
	}

	[Fact]
	public async Task Template_JsonEscaping_StaysInsideTheString()
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync("""{"a":"{{ v }}"}""", _hostileData, TemplateEscaping.Json).ConfigureAwait(true);

		JsonNode parsed = JsonNode.Parse(text)!;
		Assert.Equal(HOSTILE, parsed["a"]!.GetValue<string>());
		Assert.Single(parsed.AsObject());
	}

	[Fact]
	public async Task Template_UrlEscaping_EncodesTheValueAsOneComponent()
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync("https://example.invalid/?q={{ v }}", _hostileData, TemplateEscaping.Url).ConfigureAwait(true);

		string inserted = text["https://example.invalid/?q=".Length..];
		Assert.Equal(-1, inserted.AsSpan().IndexOfAny(_urlSyntax));
		Assert.Equal(HOSTILE, Uri.UnescapeDataString(inserted));
	}

	[Theory]
	[InlineData("{{ user.name")]
	[InlineData("{{ }}")]
	[InlineData("{{ user[ }}")]
	[InlineData("{% for x %}{{ for x in y }}")]
	public async Task Template_AnUnusablePlaceholder_Fails(string template)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync(template, "{}")).ConfigureAwait(true);
	}

	// Many small placeholders over one large value: the output limit stops the text from growing.
	[Fact]
	public async Task Template_AResultOverTheOutputLimit_Fails()
	{
		using TransformStepsHost host = new(static options => options.MaxOutputBytes = 1_000);
		string template = string.Concat(Enumerable.Repeat("{{ a }}", 10_000));
		string data = JsonSerializer.Serialize(new Dictionary<string, string> { ["a"] = new string('x', 500) });

		await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync(template, data)).ConfigureAwait(true);
	}

	// The expression ends at the braces that close the placeholder, not at braces of its own.
	[Theory]
	[InlineData("{{ '}}' }}", "}}")]
	[InlineData("{{ {a: {b: n}} }}!", "{\"a\":{\"b\":1}}!")]
	[InlineData("{{ `{\"a\":{\"b\":\"}}\"}}`.a.b }}", "}}")]
	[InlineData("{{ \"a}}b\" }}{{ '{{' }} }}", "c{{ }}")]
	public async Task Template_BracesInsideAnExpression_DoNotEndThePlaceholder(string template, string expected)
	{
		using TransformStepsHost host = new();

		string text = await host.FillAsync(template, """{"n":1,"a}}b":"c"}""").ConfigureAwait(true);

		Assert.Equal(expected, text);
	}

	[Theory]
	[InlineData("{{ a }}", """{"a":"xxxxxxxxxxxxxxxxxxxxxxxx"}""")]
	[InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "{}")]
	public async Task Template_AnInputOverTheLimit_Fails(string template, string json)
	{
		using TransformStepsHost host = new(static options => options.MaxInputBytes = 20);

		await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync(template, json)).ConfigureAwait(true);
	}

	// Each different expression is parsed and kept, so their number is limited; a repeat costs none.
	[Theory]
	[InlineData(1_000, true)]
	[InlineData(1_001, false)]
	public async Task Template_DifferentPlaceholders_AreLimited(int count, bool accepted)
	{
		using TransformStepsHost host = new();
		string template = string.Concat(Enumerable.Range(0, count).Select(static index => $"{{{{ a{index} }}}}{{{{ a0 }}}}"));

		if (accepted)
		{
			Assert.Equal(string.Empty, await host.FillAsync(template, "{}").ConfigureAwait(true));
		}
		else
		{
			await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync(template, "{}")).ConfigureAwait(true);
		}
	}

	// Each placeholder alone stays within the engine's limit of 1,000,000 work units; together they do not
	[Fact]
	public async Task Template_PlaceholdersThatTogetherNeedTooMuchWork_Fail()
	{
		using TransformStepsHost host = new();
		string json = $$"""{"a":[{{string.Join(',', Enumerable.Range(0, 100_000).Select(static _ => "1"))}}]}""";

		Assert.Equal("100000", await host.FillAsync("{{ length(a[?@ > `0`]) }}", json).ConfigureAwait(true));
		string template = string.Concat(Enumerable.Range(0, 20).Select(static index => $"{{{{ length(a[?@ > `{-index}`]) }}}}"));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync(template, json)).ConfigureAwait(true);

		Assert.Contains("LimitExceeded", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Template_AnUnknownEscaping_Fails()
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.FillAsync("{{ a }}", """{"a":"<"}""", (TemplateEscaping)99)).ConfigureAwait(true);
	}
}
