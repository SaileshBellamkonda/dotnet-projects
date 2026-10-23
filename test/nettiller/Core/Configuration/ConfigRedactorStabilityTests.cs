// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the stability of <see cref="ConfigRedactor"/>: redacting redacted text changes nothing (a whole-line extra pattern that also matches the mask, a private key block on one line whose body is blank or already
/// masked), and the cache of the extra patterns never changes what an extra pattern masks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactorStabilityTests
{
	private const int PATTERN_COUNT = 600;

	private static string ProbePattern(int index) => $"^cache-overflow-probe-{index}$";

	/// <summary>
	/// Verifies that an extra pattern without a <c>secret</c> group that also matches the mask masks a line once: the pass that follows finds the line masked and leaves it as it is, and a second redaction changes nothing.
	/// </summary>
	[Fact]
	public void Redact_WholeLinePatternThatAlsoMatchesTheMask_MasksTheLineOnceAndKeepsItsIndentation()
	{
		// Arrange
		const string TEXT = "hostname r1\n  other line\n";
		string[] patterns = [@"\S"];

		// Act
		string redacted = ConfigRedactor.Redact(TEXT, patterns);
		string again = ConfigRedactor.Redact(redacted, patterns);

		// Assert
		Assert.Equal("<redacted>\n  <redacted>\n", redacted);
		Assert.Same(redacted, again);
	}

	/// <summary>
	/// Verifies that a private key block on a single line whose body is only white space, or empty, is left as it is: there is no key material to mask, and the same instance is returned.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("-----BEGIN RSA PRIVATE KEY----- -----END RSA PRIVATE KEY-----")]
	[InlineData("-----BEGIN RSA PRIVATE KEY-----\t  \t-----END RSA PRIVATE KEY-----")]
	[InlineData("-----BEGIN RSA PRIVATE KEY----------END RSA PRIVATE KEY-----")]
	[InlineData("set private-key \"-----BEGIN EC PRIVATE KEY-----   -----END EC PRIVATE KEY-----\"")]
	public void Redact_SingleLinePrivateKeyWithABlankBody_IsLeftAsItIs(string line)
	{
		// Act
		string redacted = ConfigRedactor.Redact(line);

		// Assert
		Assert.Same(line, redacted);
	}

	/// <summary>
	/// Verifies that a private key block on a single line whose body is already the mask is left as it is, so that redacting redacted text changes nothing, and that a body with key material is masked to exactly that.
	/// </summary>
	[Fact]
	public void Redact_SingleLinePrivateKeyWhoseBodyIsTheMask_IsStable()
	{
		// Arrange
		const string MASKED = "set private-key \"-----BEGIN RSA PRIVATE KEY-----<redacted>-----END RSA PRIVATE KEY-----\"";
		const string RAW = "set private-key \"-----BEGIN RSA PRIVATE KEY-----MIIEBODY-----END RSA PRIVATE KEY-----\"";

		// Act
		string fromRaw = ConfigRedactor.Redact(RAW);
		string fromMasked = ConfigRedactor.Redact(MASKED);

		// Assert
		Assert.Equal(MASKED, fromRaw);
		Assert.Same(MASKED, fromMasked);
		Assert.Same(fromRaw, ConfigRedactor.Redact(fromRaw));
	}

	/// <summary>
	/// Verifies that the extra patterns still mask after more patterns than the cache keeps have been used: the first pattern of the list is compiled before the cache is emptied, the last one after, and a second redaction
	/// of the same text, which finds the cache in another state, gives the same text, with both lines masked.
	/// </summary>
	/// <remarks>
	/// This is a smoke test of the overflow of the cache and no more: what the cache holds is private, so the emptying of it cannot be observed, only that no pattern stops masking when it happens. The cache is process-wide and
	/// a dictionary that is safe to share, so a test that runs at the same time only compiles its own patterns again.
	/// </remarks>
	[Fact]
	public void Redact_WithMoreDistinctExtraPatternsThanTheCacheKeeps_StillMasksWithEveryPattern()
	{
		// Arrange
		string[] patterns = [.. Enumerable.Range(0, PATTERN_COUNT).Select(ProbePattern)];
		string text = $"cache-overflow-probe-0\nhostname r1\ncache-overflow-probe-{PATTERN_COUNT - 1}\n";

		// Act
		string redacted = ConfigRedactor.Redact(text, patterns);
		string again = ConfigRedactor.Redact(text, patterns);

		// Assert
		Assert.Equal("<redacted>\nhostname r1\n<redacted>\n", redacted);
		Assert.Equal(redacted, again);
	}
}
