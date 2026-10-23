// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the marker of a secret reference: a credential value is a reference only when the whole value has the exact form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c>, and anything else is a literal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretReferenceTests
{
	/// <summary>
	/// Verifies that the values of the whole form are references, with the scheme in lower case and everything after the second colon as the reference.
	/// </summary>
	/// <param name="value">The credential value.</param>
	/// <param name="scheme">The expected scheme.</param>
	/// <param name="reference">The expected reference.</param>
	[Theory]
	[InlineData("secret:env:NAME_FAKE_1", "env", "NAME_FAKE_1")]
	[InlineData("secret:vault:kv/net/core:password", "vault", "kv/net/core:password")]
	[InlineData("secret:a:b", "a", "b")]
	[InlineData("secret:VAULT:x-fake-1", "vault", "x-fake-1")]
	[InlineData("secret:Mixed-Case-2:x", "mixed-case-2", "x")]
	[InlineData("secret:a-b-1:ref with spaces ", "a-b-1", "ref with spaces ")]
	[InlineData("secret:file:line-one\nline-two", "file", "line-one\nline-two")]
	[InlineData("secret:env:secret:env:nested", "env", "secret:env:nested")]
	public void TryParseReference_WithTheWholeForm_ReturnsTheSchemeAndTheReference(string value, string scheme, string reference)
	{
		// Arrange and Act
		bool isReference = SecretDecoders.TryParseReference(value, out string actualScheme, out string actualReference);

		// Assert
		Assert.True(isReference);
		Assert.Equal(scheme, actualScheme);
		Assert.Equal(reference, actualReference);
	}

	/// <summary>
	/// Verifies that a scheme of the longest length the grammar allows is accepted, and one character more is a literal.
	/// </summary>
	[Fact]
	public void TryParseReference_AtTheLongestScheme_IsAReferenceAndOneMoreCharacterIsALiteral()
	{
		// Arrange
		string longest = "a" + new string('b', 31);
		string tooLong = longest + "c";

		// Act
		bool atLimit = SecretDecoders.TryParseReference($"secret:{longest}:x", out string scheme, out _);
		bool overLimit = SecretDecoders.TryParseReference($"secret:{tooLong}:x", out _, out _);

		// Assert
		Assert.True(atLimit);
		Assert.Equal(longest, scheme);
		Assert.False(overLimit);
	}

	/// <summary>
	/// Verifies that every other value is a literal: a value that merely starts with another scheme prefix, holds the marker elsewhere, or has a marker that is not of the whole form is never taken for a reference.
	/// </summary>
	/// <param name="value">The credential value.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("secret:")]
	[InlineData("secret::x")]
	[InlineData("secret:env")]
	[InlineData("secret:env:")]
	[InlineData("Secret:env:x")]
	[InlineData("SECRET:env:x")]
	[InlineData(" secret:env:x")]
	[InlineData("\tsecret:env:x")]
	[InlineData("xsecret:env:y")]
	[InlineData("p4ss-fake-secret:env:x")]
	[InlineData("env:NAME_FAKE_1")]
	[InlineData("file:/some/fake/path")]
	[InlineData("env:secret:x")]
	[InlineData("secret:bad_scheme:x")]
	[InlineData("secret:1abc:x")]
	[InlineData("secret:-abc:x")]
	[InlineData("secret:abc def:x")]
	[InlineData("secret:ab.c:x")]
	[InlineData("secret:ab\u00e9c:x")]
	[InlineData("secret:secret")]
	[InlineData("literal-p4ss-fake")]
	public void TryParseReference_WithAnythingElse_IsALiteral(string? value)
	{
		// Arrange and Act
		bool isReference = SecretDecoders.TryParseReference(value, out string scheme, out string reference);

		// Assert
		Assert.False(isReference);
		Assert.Equal(string.Empty, scheme);
		Assert.Equal(string.Empty, reference);
	}

	/// <summary>
	/// Verifies the grammar of the scheme a decoder declares: one to 32 characters, a lower-case letter and then lower-case letters, digits or hyphens.
	/// </summary>
	/// <param name="scheme">The declared scheme.</param>
	/// <param name="expected">Whether the grammar accepts it.</param>
	[Theory]
	[InlineData("a", true)]
	[InlineData("env", true)]
	[InlineData("vault-2", true)]
	[InlineData("a1", true)]
	[InlineData("abcdefghijklmnopqrstuvwxyz012345", true)]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456", false)]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData("1a", false)]
	[InlineData("-a", false)]
	[InlineData("a_b", false)]
	[InlineData("a b", false)]
	[InlineData("a:b", false)]
	[InlineData("Vault", false)]
	[InlineData("a\u00e9", false)]
	public void IsValidScheme_AppliesTheGrammar(string? scheme, bool expected) => Assert.Equal(expected, SecretDecoders.IsValidScheme(scheme));
}
