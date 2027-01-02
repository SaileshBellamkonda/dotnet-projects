// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

/// <summary>The forms in which a secret is taken out.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretScrubberTests
{
	private const string SECRET = "first \"line\" 77aa\nsecond\\line 88bb";

	[Theory]
	[InlineData("first \"line\" 77aa\nsecond\\line 88bb")]
	[InlineData("first \"line\" 77aa\r\nsecond\\line 88bb")]
	[InlineData("first \\\"line\\\" 77aa\\nsecond\\\\line 88bb")]
	[InlineData("first \\u0022line\\u0022 77aa\\nsecond\\\\line 88bb")]
	[InlineData("first \\\"line\\\" 77aa\\r\\nsecond\\\\line 88bb")]
	public void Apply_TakesOutEveryForm(string printed)
		=> Assert.Equal("a [redacted] b", new SecretScrubber([SECRET]).Apply($"a {printed} b"));

	[Fact]
	public void Apply_TakesOutALongLineByItself_AndKeepsShortAndBlankText()
	{
		SecretScrubber scrubber = new(["{\n  \"key\": \"abcdefgh\"\n}", "   "]);

		Assert.Equal("x [redacted] { }", scrubber.Apply("x \"key\": \"abcdefgh\" { }"));
	}
}
