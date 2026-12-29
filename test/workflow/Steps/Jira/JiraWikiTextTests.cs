// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers the escaping of a plain text for a comment of the service desk API, which Jira reads as wiki markup. A backslash takes the meaning
/// from the character after it. A backslash of the text itself is followed by the invisible word joiner, U+2060, because two backslashes are a
/// line break of the markup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraWikiTextTests
{
	[Theory]
	[InlineData("see [the report|http://evil.example] now", @"see \[the report\|http://evil.example\] now")]
	[InlineData("[~accountid:5b10a2844c20165700ede21g] look", @"\[\~accountid:5b10a2844c20165700ede21g\] look")]
	[InlineData("!http://evil.example/pixel.png!", @"\!http://evil.example/pixel.png\!")]
	[InlineData("!screen.png|thumbnail!", @"\!screen.png\|thumbnail\!")]
	[InlineData("{code}x{code} {color:red}y{color}", @"\{code\}x\{code\} \{color:red\}y\{color\}")]
	[InlineData("*bold* _it_ -gone- +new+ ^up^ ~down~", @"\*bold\* \_it\_ \-gone\- \+new\+ \^up\^ \~down\~")]
	[InlineData("# one\n- two\n|| head || (y) ---", "\\# one\n\\- two\n\\|\\| head \\|\\| \\(y\\) \\-\\-\\-")]
	[InlineData("??cited??", @"\?\?cited\?\?")]
	public void Markup_IsEscaped(string text, string written) => Assert.Equal(written, JiraWikiText.Escape(text));

	// A lone question mark means nothing to the markup, and a backslash before each would be left in what a raw read shows.
	[Theory]
	[InlineData("Why? Because. 100% sure: done; a=b, c/d & e < f > g \"h\" 'i' @j")]
	[InlineData("https://your-domain.example/a_b-c/d~e?f=1&g=2#h")]
	[InlineData("write to mailto:on_call-team@example.com today")]
	public void TextAndAddresses_AreLeftAsTheyAre(string text) => Assert.Equal(text, JiraWikiText.Escape(text));

	// The markup after an address is escaped again: the address ends where a link of Jira ends.
	[Theory]
	[InlineData("http://a.example/x_y.", "http://a.example/x_y.")]
	[InlineData("(http://a.example/x_y)", @"\(http://a.example/x_y\)")]
	[InlineData("http://a.example/x_y [z]", @"http://a.example/x_y \[z\]")]
	[InlineData("HTTP://a.example/x_y", @"HTTP://a.example/x\_y")]
	public void AnAddress_EndsWhereItsLinkEnds(string text, string written) => Assert.Equal(written, JiraWikiText.Escape(text));

	[Theory]
	[InlineData(@"C:\dir\file", "C:\\\u2060dir\\\u2060file")]
	[InlineData(@"\\server", "\\\u2060\\\u2060server")]
	[InlineData(@"a\*b", "a\\\u2060\\*b")]
	[InlineData(@"end\", "end\\\u2060")]
	public void ABackslashOfTheText_EscapesNothing(string text, string written) => Assert.Equal(written, JiraWikiText.Escape(text));

	// A heading and a quote have no character to put a backslash before.
	[Theory]
	[InlineData("h1. title", "h\u20601. title")]
	[InlineData("a\n  h6. title", "a\n  h\u20606. title")]
	[InlineData("bq. said", "b\u2060q. said")]
	[InlineData("see h1. and bq.", "see h1. and bq.")]
	public void AHeadingAndAQuote_AreBroken(string text, string written) => Assert.Equal(written, JiraWikiText.Escape(text));

	[Fact]
	public void LineBreaks_BecomeOneKind() => Assert.Equal("a\nb\nc", JiraWikiText.Escape("a\r\nb\rc"));
}
