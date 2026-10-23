// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Characterization of what <see cref="SecretMasker.MaskConfig"/> masks today with the redaction rules that live in NetTiller.Core: the secret values of rows that belong to one platform family, and of the two rules that need the lines before a
/// line. The masker applies the shared built-in redaction, not the redaction of a container, so a row that leaves the built-in rules without the masker being given the redaction of its container is no longer masked in a transcript; this test
/// turns red on that day, with fixed input and fixed output.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretMaskerBuiltInRowsTests
{
	/// <summary>
	/// Verifies that the masker masks the value of a row that belongs to one platform family and that no generic rule knows: a quoted value that carries a comment marking it secret, a cipher between its delimiters, a value after the keyword
	/// that marks an encrypted value, and the text of an XML element that holds a hash.
	/// </summary>
	/// <param name="line">The line a device prints.</param>
	/// <param name="expected">The line with the value masked.</param>
	[Theory]
	[InlineData("    somename \"platformvalue\"; ## SECRET-DATA", "    somename <redacted>; ## SECRET-DATA")]
	[InlineData("    somevalue %^%#Zk8s2Qp0r1%^%#", "    somevalue <redacted>")]
	[InlineData("    set sometag enc AbCdEf0123456789", "    set sometag enc <redacted>")]
	[InlineData("    <hash>AbCd1234Xy</hash>", "    <hash><redacted></hash>")]
	public void MaskConfig_OnARowOfOnePlatformFamily_MasksItsValue(string line, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string masked = SecretMasker.Empty.MaskConfig(line);

		// Assert
		Assert.Equal(expected, masked);
	}

	/// <summary>
	/// Verifies that the masker masks the name field of a line inside the community block that a line of indentation zero opens, and leaves the same field alone outside that block and after the block ended.
	/// </summary>
	[Fact]
	public void MaskConfig_OnTheBlockRuleThatNeedsTheLinesBeforeALine_MasksTheFieldOnlyInsideTheBlock()
	{
		// Arrange
		const string Text = "config system global\n    set name \"hostname1\"\nend\nconfig system snmp community\n    edit 1\n        set name \"pubcomm\"\n    next\nend\nconfig system global\n    set name \"hostname2\"";

		// Act
		string masked = SecretMasker.Empty.MaskConfig(Text);

		// Assert
		Assert.Equal("config system global\n    set name \"hostname1\"\nend\nconfig system snmp community\n    edit 1\n        set name <redacted>\n    next\nend\nconfig system global\n    set name \"hostname2\"", masked);
	}

	/// <summary>
	/// Verifies that the masker masks the community of a line inside a trap-target brace block, and leaves a community line outside that block and after the block closed alone.
	/// </summary>
	[Fact]
	public void MaskConfig_OnTheBraceBlockRuleThatNeedsTheLinesBeforeALine_MasksTheCommunityOnlyInsideTheBlock()
	{
		// Arrange
		const string Text = "snmp {\n    community 65000:100\n    trap-target 192.0.2.5 {\n        community TRAPNAME9\n    }\n    community 65000:200\n}";

		// Act
		string masked = SecretMasker.Empty.MaskConfig(Text);

		// Assert
		Assert.Equal("snmp {\n    community 65000:100\n    trap-target 192.0.2.5 {\n        community <redacted>\n    }\n    community 65000:200\n}", masked);
	}
}
