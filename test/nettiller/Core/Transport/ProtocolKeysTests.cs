// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of <see cref="ProtocolKeys"/>: the grammar of a protocol key (1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter, no underscore), the refusal with a fixed message, and the folding of capitals.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProtocolKeysTests
{
	private const string FIXED_MESSAGE = "A transport name is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed.";

	/// <summary>
	/// Verifies that the longest key is 32 characters, as a fixed number and not as the constant the code reads.
	/// </summary>
	[Fact]
	public void MaxLength_Is32() => Assert.Equal(32, ProtocolKeys.MAX_LENGTH);

	/// <summary>
	/// Verifies that a key of the grammar is valid: the two first-party keys, a custom key, a single letter, letters with digits and hyphens, a trailing hyphen, and the ends of the ranges of letters and digits after the first character.
	/// </summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("telnet")]
	[InlineData("serial")]
	[InlineData("a")]
	[InlineData("a1")]
	[InlineData("acme-link")]
	[InlineData("acme-")]
	[InlineData("a-1-b")]
	[InlineData("x0123456789012345678901234567890")]
	[InlineData("az")]
	[InlineData("za")]
	[InlineData("a0")]
	[InlineData("a9")]
	[InlineData("a09")]
	public void IsValid_WithAKeyOfTheGrammar_ReturnsTrue(string key) => Assert.True(ProtocolKeys.IsValid(key));

	/// <summary>
	/// Verifies that a string outside the grammar is not a key: empty or blank, with a space, a tab, a line break, a dot, a capital, a character outside ASCII (an accented letter first, a full-width letter, a digit of another script),
	/// an underscore, a digit or hyphen first, a character next to the end of a range of letters or digits, or more than 32 characters.
	/// </summary>
	/// <param name="key">The string.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Ssh")]
	[InlineData("SSH")]
	[InlineData("aCME")]
	[InlineData("1abc")]
	[InlineData("-abc")]
	[InlineData("a_b")]
	[InlineData("_serial")]
	[InlineData("a b")]
	[InlineData(" ab")]
	[InlineData("ab ")]
	[InlineData("a.b")]
	[InlineData("aé")]
	[InlineData("中")]
	[InlineData("a\u212A")]
	[InlineData("x01234567890123456789012345678901")]
	[InlineData("\u00e9a")]
	[InlineData("\uFF41bc")]
	[InlineData("a\u0663")]
	[InlineData("a\t")]
	[InlineData("a\n")]
	[InlineData("a`")]
	[InlineData("a{")]
	[InlineData("a/")]
	[InlineData("a:")]
	[InlineData("a@")]
	[InlineData("a[")]
	[InlineData("`a")]
	[InlineData("{a")]
	public void IsValid_WithAStringOutsideTheGrammar_ReturnsFalse(string key) => Assert.False(ProtocolKeys.IsValid(key));

	/// <summary>
	/// Verifies that <see langword="null"/> is not a key, and is answered with <see langword="false"/> and not an exception.
	/// </summary>
	[Fact]
	public void IsValid_WithNull_ReturnsFalse() => Assert.False(ProtocolKeys.IsValid(null));

	/// <summary>
	/// Verifies the bounds of the length: 1 and 32 characters are keys, none and 33 are not.
	/// </summary>
	/// <param name="length">The number of characters of a key made of the letter a.</param>
	/// <param name="expected">Whether such a string is a key.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(2, true)]
	[InlineData(31, true)]
	[InlineData(32, true)]
	[InlineData(33, false)]
	[InlineData(64, false)]
	public void IsValid_WithALength_AcceptsFrom1To32Characters(int length, bool expected) => Assert.Equal(expected, ProtocolKeys.IsValid(new string('a', length)));

	/// <summary>
	/// Verifies that the first character must be a lower-case letter: a letter passes, a digit, a hyphen and a capital do not, whatever follows.
	/// </summary>
	/// <param name="key">The string.</param>
	/// <param name="expected">Whether it is a key.</param>
	[Theory]
	[InlineData("a", true)]
	[InlineData("z9", true)]
	[InlineData("0", false)]
	[InlineData("9z", false)]
	[InlineData("-", false)]
	[InlineData("-a", false)]
	[InlineData("A", false)]
	[InlineData("Az", false)]
	public void IsValid_WithTheFirstCharacter_NeedsALowerCaseLetter(string key, bool expected) => Assert.Equal(expected, ProtocolKeys.IsValid(key));

	/// <summary>
	/// Verifies that an underscore is refused anywhere in the string, so a key is one word that is never mistaken for a device type key.
	/// </summary>
	/// <param name="key">The string.</param>
	[Theory]
	[InlineData("_")]
	[InlineData("a_")]
	[InlineData("_a")]
	[InlineData("a_b")]
	[InlineData("cisco_ios")]
	public void IsValid_WithAnUnderscore_ReturnsFalse(string key) => Assert.False(ProtocolKeys.IsValid(key));

	/// <summary>
	/// Verifies that a capital is refused in any position, so a key is compared as it is written.
	/// </summary>
	/// <param name="key">The string.</param>
	[Theory]
	[InlineData("A")]
	[InlineData("aB")]
	[InlineData("abC")]
	[InlineData("ssH")]
	public void IsValid_WithACapital_ReturnsFalse(string key) => Assert.False(ProtocolKeys.IsValid(key));

	/// <summary>
	/// Verifies that a key is returned as it is, the same instance, and not copied.
	/// </summary>
	[Fact]
	public void Require_WithAKey_ReturnsTheSameInstance()
	{
		// Arrange
		string key = string.Join('-', "acme", "link");

		// Act
		string result = ProtocolKeys.Require(key, "name");

		// Assert
		Assert.Same(key, result);
	}

	/// <summary>
	/// Verifies that a string outside the grammar is refused with an argument exception that names the parameter and carries the fixed text alone, so the message never quotes the string.
	/// </summary>
	/// <param name="key">The string.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Zzz_secret")]
	[InlineData("1zzz")]
	[InlineData("x01234567890123456789012345678901")]
	public void Require_WithAStringOutsideTheGrammar_ThrowsWithTheFixedMessage(string key)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => ProtocolKeys.Require(key, "transport"));

		// Assert
		Assert.Equal("transport", exception.ParamName);
		Assert.Equal(FIXED_MESSAGE + " (Parameter 'transport')", exception.Message);
	}

	/// <summary>
	/// Verifies that <see langword="null"/> is an argument error of its own, which names the parameter.
	/// </summary>
	[Fact]
	public void Require_WithNull_ThrowsArgumentNull()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => ProtocolKeys.Require(null, "transport"));

		// Assert
		Assert.Equal("transport", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the capitals of ASCII are lower-cased and nothing else changes.
	/// </summary>
	/// <param name="key">The string.</param>
	/// <param name="expected">The folded string.</param>
	[Theory]
	[InlineData("SSH", "ssh")]
	[InlineData("Telnet", "telnet")]
	[InlineData("Acme-Link", "acme-link")]
	[InlineData("A1B2", "a1b2")]
	[InlineData("aBc_D", "abc_d")]
	[InlineData("A", "a")]
	[InlineData("Z", "z")]
	[InlineData("AZaz", "azaz")]
	[InlineData("ssh", "ssh")]
	[InlineData("", "")]
	public void Fold_WithCapitals_LowerCasesThem(string key, string expected) => Assert.Equal(expected, ProtocolKeys.Fold(key));

	/// <summary>
	/// Verifies that a character outside ASCII is never folded, even one that the invariant culture lower-cases (the Kelvin sign and an accented capital), so the grammar refuses it afterwards.
	/// </summary>
	/// <param name="key">The string.</param>
	/// <param name="expected">The folded string.</param>
	[Theory]
	[InlineData("\u212A", "\u212A")]
	[InlineData("\u00C9", "\u00C9")]
	[InlineData("A\u212A", "a\u212A")]
	[InlineData("A\u00C9", "a\u00C9")]
	[InlineData("\u00C9A", "\u00C9a")]
	public void Fold_WithACharacterOutsideAscii_LeavesItAlone(string key, string expected)
	{
		// Act
		string folded = ProtocolKeys.Fold(key);

		// Assert
		Assert.Equal(expected, folded);
		Assert.False(ProtocolKeys.IsValid(folded));
	}

	/// <summary>
	/// Verifies that a string without a capital is returned as it is, the same instance, so the common case allocates nothing.
	/// </summary>
	[Fact]
	public void Fold_WithoutACapital_ReturnsTheSameInstance()
	{
		// Arrange
		string key = string.Join('-', "ssh", "1");

		// Act
		string folded = ProtocolKeys.Fold(key);

		// Assert
		Assert.Same(key, folded);
	}

	/// <summary>
	/// Verifies that <see langword="null"/> is an argument error that names the parameter.
	/// </summary>
	[Fact]
	public void Fold_WithNull_ThrowsArgumentNull()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => ProtocolKeys.Fold(null!));

		// Assert
		Assert.Equal("key", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a folded string of the grammar is a key, which is how a name that a host wrote with capitals is accepted.
	/// </summary>
	[Fact]
	public void Fold_ThenIsValid_AcceptsACapitalisedKey()
	{
		// Act
		string folded = ProtocolKeys.Fold("Acme-Link");

		// Assert
		Assert.True(ProtocolKeys.IsValid(folded));
		Assert.False(ProtocolKeys.IsValid("Acme-Link"));
	}
}
