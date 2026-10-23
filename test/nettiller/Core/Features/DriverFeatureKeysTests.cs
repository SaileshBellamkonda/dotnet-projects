// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="DriverFeatureKeys"/>: the keys of the data attached to a driver on the platform-data seam, in particular the key that is longer than a name may be, which is cut and ends in a fingerprint of the whole key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverFeatureKeysTests
{
	private const int MAX_LENGTH = 64;

	/// <summary>
	/// Verifies that a key that fits within the longest length is the kind, a dot and the names, as they are.
	/// </summary>
	[Fact]
	public void Alias_WithAShortAlias_ReturnsTheKindAndTheAlias()
	{
		// Act
		string key = DriverFeatureKeys.Alias("lab_ios");

		// Assert
		Assert.Equal("alias.lab_ios", key);
	}

	/// <summary>
	/// Verifies the bound: a key of exactly 64 characters is not cut, and one character more is, to 64 characters again.
	/// </summary>
	[Fact]
	public void Alias_AtTheLengthBound_IsKeptAndOneCharacterMoreIsCut()
	{
		// Arrange
		string atBound = new('a', MAX_LENGTH - "alias.".Length);
		string overBound = new('a', MAX_LENGTH - "alias.".Length + 1);

		// Act
		string kept = DriverFeatureKeys.Alias(atBound);
		string cut = DriverFeatureKeys.Alias(overBound);

		// Assert
		Assert.Equal("alias." + atBound, kept);
		Assert.Equal(MAX_LENGTH, cut.Length);
		Assert.NotEqual("alias." + overBound, cut);
		Assert.True(FeatureNames.IsValidName(cut));
	}

	/// <summary>
	/// Verifies that a key that is too long keeps its first 55 characters, then a hyphen, then the fingerprint of the whole key, so that the cut key still names the kind and the first names. The expected key is a literal:
	/// <c>alias.</c> and 49 letters, a hyphen, and the FNV-1a (32 bits) fingerprint of <c>alias.</c> followed by the 100 letters.
	/// </summary>
	[Fact]
	public void Alias_WithAKeyLongerThanTheBound_KeepsThePrefixAndEndsInTheFingerprintOfTheWholeKey()
	{
		// Arrange
		string alias = new('a', 100);

		// Act
		string key = DriverFeatureKeys.Alias(alias);

		// Assert
		Assert.Equal(MAX_LENGTH, key.Length);
		Assert.Equal("alias.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa-879207ef", key);
	}

	/// <summary>
	/// Verifies that two keys that share their first characters and differ only after the cut get different keys, because the fingerprint covers the whole key.
	/// </summary>
	[Fact]
	public void Alias_WithTwoLongAliasesThatDifferAfterTheCut_ReturnsDifferentKeys()
	{
		// Arrange
		string common = new('a', 100);

		// Act
		string first = DriverFeatureKeys.Alias(common + "1");
		string second = DriverFeatureKeys.Alias(common + "2");

		// Assert
		Assert.NotEqual(first, second);
		Assert.Equal(first[..55], second[..55]);
		Assert.Equal(DriverFeatureKeys.Alias(common + "1"), first);
	}

	/// <summary>
	/// Verifies that the key of a command set and the key of an extension, which joins the platform and the key of the extension, are cut the same way when they are too long. The expected keys are literals, with the
	/// FNV-1a (32 bits) fingerprint of the whole key at the end.
	/// </summary>
	[Fact]
	public void CommandSetAndExtension_WithLongNames_AreCutToTheBoundWithAFingerprint()
	{
		// Arrange
		string commandSetName = new('c', 80);
		string platform = new('p', 40);
		string extensionKey = new('k', 40);

		// Act
		string commandSet = DriverFeatureKeys.CommandSet(commandSetName);
		string extension = DriverFeatureKeys.Extension(platform, extensionKey);

		// Assert
		Assert.Equal("command-set.ccccccccccccccccccccccccccccccccccccccccccc-ad05db7f", commandSet);
		Assert.Equal("extension.pppppppppppppppppppppppppppppppppppppppp.kkkk-ec823a2e", extension);
		Assert.Equal(MAX_LENGTH, commandSet.Length);
		Assert.Equal(MAX_LENGTH, extension.Length);
	}

	/// <summary>
	/// Verifies that the key of a signature ends in the fingerprint of its content, so two signatures of one platform get two keys.
	/// </summary>
	[Fact]
	public void Signature_OfTwoSignaturesOfOnePlatform_ReturnsDifferentKeys()
	{
		// Arrange
		DetectionSignature first = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		DetectionSignature second = new() { Command = "show version", Pattern = "Acme OS", Priority = 91 };

		// Act
		string firstKey = DriverFeatureKeys.Signature("acme_os", first);
		string secondKey = DriverFeatureKeys.Signature("acme_os", second);

		// Assert
		Assert.StartsWith("signature.acme_os.", firstKey, StringComparison.Ordinal);
		Assert.StartsWith("signature.acme_os.", secondKey, StringComparison.Ordinal);
		Assert.NotEqual(firstKey, secondKey);
		Assert.Equal(DriverFeatureKeys.Signature("acme_os", new DetectionSignature { Command = "show version", Pattern = "Acme OS", Priority = 90 }), firstKey);
	}

	/// <summary>
	/// Verifies that a missing signature is a null argument.
	/// </summary>
	[Fact]
	public void Signature_WithNull_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => DriverFeatureKeys.Signature("acme_os", null!));

		// Assert
		Assert.Equal("signature", failure.ParamName);
	}

	/// <summary>
	/// Verifies the fingerprint against the published test vectors of FNV-1a (32 bits), which makes it stable across runs and across releases, as a key that appears in a log must be.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The fingerprint that is expected.</param>
	[Theory]
	[InlineData("", "811c9dc5")]
	[InlineData("a", "e40c292c")]
	[InlineData("foobar", "bf9cf968")]
	public void Fingerprint_OfATextWithAPublishedVector_ReturnsTheVector(string text, string expected)
	{
		// Act
		string fingerprint = DriverFeatureKeys.Fingerprint(text);

		// Assert
		Assert.Equal(expected, fingerprint);
	}
}
