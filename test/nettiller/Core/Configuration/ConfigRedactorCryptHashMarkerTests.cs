// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests that <see cref="ConfigRedactor"/> masks a line longer than the scan limit when it holds the marker of a crypt-style password hash, as it does for a line that holds a secret-like word.
/// </summary>
/// <remarks>
/// No rule runs on a line that long, so the markers are the only evidence the redactor has that the line carries a hash.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactorCryptHashMarkerTests
{
	private const int OVERLONG_LENGTH = 5000;

	/// <summary>
	/// Verifies that an over-long line that holds a crypt-style hash is masked whole, keeping its indentation, and that redacting the result again changes nothing.
	/// </summary>
	/// <param name="hash">The hash, with its marker.</param>
	[Theory]
	[InlineData("$1$salt$hashvalue")]
	[InlineData("$5$salt$hashvalue")]
	[InlineData("$6$salt$hashvalue")]
	[InlineData("$8$salt$hashvalue")]
	[InlineData("$2y$10$saltandhashvalue")]
	[InlineData("$y$j9T$salt$hashvalue")]
	public void Redact_WithAnOverlongLineThatHoldsACryptHash_MasksTheLine(string hash)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(hash);
		string line = "  " + new string('x', OVERLONG_LENGTH) + " " + hash;

		// Act
		string redacted = ConfigRedactor.Redact(line);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.Equal("  <redacted>", redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies that an over-long line without a marker, even one with a dollar sign and a digit in it, is left as it is.
	/// </summary>
	[Fact]
	public void Redact_WithAnOverlongLineThatHoldsNoMarker_LeavesTheLineAlone()
	{
		// Arrange
		string line = new string('y', OVERLONG_LENGTH) + " costs $5 each, or $6 for two";

		// Act
		string redacted = ConfigRedactor.Redact(line);

		// Assert
		Assert.Equal(line, redacted);
	}
}
