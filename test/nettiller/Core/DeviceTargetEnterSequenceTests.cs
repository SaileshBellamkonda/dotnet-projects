// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceTarget.EnterSequence"/>: that a name is stored as characters, that a value that is not valid is refused when the target is made, and that the setting is part of the value of the target.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTargetEnterSequenceTests
{
	/// <summary>
	/// Verifies that the setting is stored as characters, whether it was given as characters or as a name, and that none is the default.
	/// </summary>
	/// <param name="value">The value given.</param>
	/// <param name="expected">The characters that are stored.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData("\r", "\r")]
	[InlineData("CR", "\r")]
	[InlineData("lf", "\n")]
	[InlineData("CRLF", "\r\n")]
	public void EnterSequence_IsStoredAsCharacters(string? value, string? expected)
	{
		// Act
		DeviceTarget target = new("host.example.com") { EnterSequence = value };

		// Assert
		Assert.Equal(expected, target.EnterSequence);
	}

	/// <summary>
	/// Verifies that a value that is not valid is refused when the target is made or copied, without repeating it.
	/// </summary>
	[Fact]
	public void EnterSequence_WithAnInvalidValue_ThrowsWhenTheTargetIsMade()
	{
		// Arrange
		DeviceTarget valid = new("host.example.com");

		// Act
		ArgumentException made = Assert.Throws<ArgumentException>(static () => new DeviceTarget("host.example.com") { EnterSequence = "zz-secret" });
		ArgumentException copied = Assert.Throws<ArgumentException>(() => valid with { EnterSequence = string.Empty });

		// Assert
		Assert.Equal("EnterSequence", made.ParamName);
		Assert.DoesNotContain("zz-secret", made.Message, StringComparison.Ordinal);
		Assert.Equal("EnterSequence", copied.ParamName);
	}

	/// <summary>
	/// Verifies that two targets differ when their sequences differ, and are equal when one holds a name and the other the characters.
	/// </summary>
	[Fact]
	public void EnterSequence_TakesPartInTheEqualityOfTheTarget()
	{
		// Arrange
		DeviceTarget plain = new("host.example.com");
		DeviceTarget named = new("host.example.com") { EnterSequence = "CR" };
		DeviceTarget characters = new("host.example.com") { EnterSequence = "\r" };

		// Assert
		Assert.NotEqual(plain, named);
		Assert.Equal(named, characters);
	}
}
