// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for <see cref="ConfigHash"/>: the upper-case SHA-256 convention, golden vectors, and normalization.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashTests
{
	#region Compute

	/// <summary>
	/// Verifies golden vectors (computed independently with <c>sha256sum</c>) so that the hash of a configuration never changes silently.
	/// </summary>
	[Theory]
	[InlineData("hostname r1\n!\nend", "1AF12A008C33DC04B225FD27FFA1802C99D535A043CFEB3AEEC9B60B6D49D199")]
	[InlineData("", "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855")]
	[InlineData("café 中文\nline2", "B2772F34493DFCFA170065E4D67585BEFA0D7256631311E75EF8637BB554CA2A")]
	[InlineData("hostname edge-r1\n!\nntp server 10.0.0.1\n!\nend", "BED0EEC2FB743E548510E8905121D3C25DFAE01E7007E4EB11EDBA8F9C2839F9")]
	public void Compute_WithGoldenVector_ReturnsTheExpectedUpperCaseHash(string text, string expected)
	{
		// Arrange & Act
		string hash = ConfigHash.Compute(text);

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(ConfigHash.HEX_LENGTH, hash.Length);
		Assert.Equal(hash.ToUpperInvariant(), hash);
	}

	/// <summary>
	/// Verifies that large text (beyond the stack buffer) hashes to the same value as the framework's SHA-256 of its UTF-8 bytes.
	/// </summary>
	[Fact]
	public void Compute_WithLargeText_MatchesTheFrameworkHash()
	{
		// Arrange
		string text = string.Concat(Enumerable.Repeat("interface GigabitEthernet0/1 é\n description uplink\n", 5000));
		string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

		// Act
		string hash = ConfigHash.Compute(text);
		string spanHash = ConfigHash.Compute(text.AsSpan());

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(expected, spanHash);
	}

	/// <summary>
	/// Verifies argument validation.
	/// </summary>
	[Fact]
	public void Compute_WithNull_Throws()
	{
		// Arrange, Act & Assert
		Assert.Throws<ArgumentNullException>(() => ConfigHash.Compute((string)null!));
	}

	#endregion

	#region ComputeNormalized

	/// <summary>
	/// Verifies that two reads of the same configuration that differ only in volatile lines, line endings, and trailing whitespace hash identically.
	/// </summary>
	[Fact]
	public void ComputeNormalized_WithVolatileDifferences_ReturnsTheSameHash()
	{
		// Arrange
		const string FIRST = "Building configuration...\r\nCurrent configuration : 100 bytes\r\n! Last configuration change at 10:00:00 UTC Mon Jan 1 2024\r\nhostname r1  \r\nend\r\n";
		const string SECOND = "Building configuration...\nCurrent configuration : 250 bytes\n! Last configuration change at 11:30:00 UTC Tue Jan 2 2024 by ops\nhostname r1\nend";

		// Act
		string first = ConfigHash.ComputeNormalized(FIRST, "cisco_ios", HostNormalizer.Instance);
		string second = ConfigHash.ComputeNormalized(SECOND, "cisco_ios", HostNormalizer.Instance);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(ConfigHash.Compute("hostname r1\nend"), first);
	}

	/// <summary>
	/// Verifies that a real configuration change changes the hash.
	/// </summary>
	[Fact]
	public void ComputeNormalized_WithAChangedLine_ReturnsADifferentHash()
	{
		// Arrange & Act
		string before = ConfigHash.ComputeNormalized("hostname r1\nntp server 10.0.0.1", "cisco_ios", HostNormalizer.Instance);
		string after = ConfigHash.ComputeNormalized("hostname r1\nntp server 10.0.0.2", "cisco_ios", HostNormalizer.Instance);

		// Assert
		Assert.NotEqual(before, after);
	}

	/// <summary>
	/// Verifies that a custom normalizer is honoured.
	/// </summary>
	[Fact]
	public void ComputeNormalized_WithACustomNormalizer_UsesIt()
	{
		// Arrange
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add("^ntp ");
		ConfigNormalizer normalizer = new(options);

		// Act
		string withNtp = ConfigHash.ComputeNormalized("hostname r1\nntp server 10.0.0.1", "cisco_ios", normalizer);
		string without = ConfigHash.ComputeNormalized("hostname r1", "cisco_ios", normalizer);

		// Assert
		Assert.Equal(without, withNtp);
	}

	#endregion

	#region AreEqual

	/// <summary>
	/// Verifies the comparison of hexadecimal digests, which devices print in lower case.
	/// </summary>
	[Theory]
	[InlineData("ABCDEF", "abcdef", true)]
	[InlineData("ABCDEF", "ABCDEF", true)]
	[InlineData("ABCDEF", "ABCDEE", false)]
	[InlineData("", "", false)]
	[InlineData(null, "ABC", false)]
	[InlineData("ABC", null, false)]
	public void AreEqual_WithDigests_ComparesIgnoringCase(string? left, string? right, bool expected)
	{
		// Arrange & Act
		bool result = ConfigHash.AreEqual(left, right);

		// Assert
		Assert.Equal(expected, result);
	}

	#endregion
}
