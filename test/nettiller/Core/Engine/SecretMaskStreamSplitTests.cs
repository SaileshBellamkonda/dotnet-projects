// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of piece-wise masking over every way of cutting a text: no part of a secret is released, only what could still be part of a secret is held, and the end of the text releases none of it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretMaskStreamSplitTests
{
	private const string MASK = SecretSet.MASK;

	// Secrets that overlap one another, that hold a line break, that start with a character that is not part of a word, and short ones.
	private static readonly string[] _secrets = ["login-p4ssword", "p4ssword-enable", "line-one\nline-two", "s3cret", "abc", "!pw!"];

	/// <summary>
	/// Verifies that a text cut into three pieces anywhere, and into single characters, releases what masking the whole gives; only the mask of occurrences that touch can appear once for each of them.
	/// </summary>
	/// <param name="text">The text. It ends in a character that no secret starts with, and no short secret in it follows a character of a word.</param>
	[Theory]
	[InlineData("user typed login-p4ssword, then s3cret and s3crets.\n")]
	[InlineData("login-p4ssword-enable and login-p4sswordlogin-p4ssword.")]
	[InlineData("abc abcd (abc) abc_ ab. !pw! x!pw!y !pw!pw! s3cret!pw! .")]
	[InlineData("banner line-one\nline-two end\nline-one\nline-three.")]
	[InlineData("xxlogin-p4sswordyy log login-p4 p4ss login-login-p4ssword.")]
	public void Push_WithTheTextInAnyPieces_ReleasesNoPartOfASecret(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		SecretMasker masker = new(_secrets);
		string expected = Joined(masker.Mask(text));
		List<string[]> splits = [[.. text.Select(static character => character.ToString())]];
		for (int first = 0; first <= text.Length; first++)
		{
			for (int second = first; second <= text.Length; second++)
			{
				splits.Add([text[..first], text[first..second], text[second..]]);
			}
		}

		// Act and Assert
		Assert.All(splits, pieces => Assert.Equal(expected, Joined(Run(masker.OpenStream(), pieces))));
	}

	/// <summary>
	/// Verifies that a text that ends in the beginning of a secret, or in a whole secret, releases the mask in its place however it is cut.
	/// </summary>
	[Fact]
	public void Complete_WithAnyBeginningOfASecretAtTheEnd_ReleasesTheMaskInItsPlace()
	{
		// Arrange
		const string Before = "value: ";
		SecretMasker masker = new(_secrets);

		foreach (string secret in _secrets)
		{
			for (int length = 1; length <= secret.Length; length++)
			{
				string text = Before + secret[..length];
				for (int cut = 0; cut <= text.Length; cut++)
				{
					// Act
					string released = Run(masker.OpenStream(), [text[..cut], text[cut..]]);

					// Assert
					Assert.Equal(Before + MASK, released);
				}
			}
		}
	}

	/// <summary>
	/// Verifies where the held end starts: at the earliest position from which the rest is the beginning of a secret, a short word secret only at a word boundary.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="released">What is released.</param>
	/// <param name="held">What is held, as it was received.</param>
	[Theory]
	[InlineData("see login-p4ssword", "see ", "login-p4ssword")]
	[InlineData("login-p4ssword and login-p4", MASK + " and ", "login-p4")]
	[InlineData("login-p4sswordlog", MASK, "log")]
	[InlineData("zz abcde", "zz ", "abcde")]
	[InlineData("x!p", "x", "!p")]
	[InlineData("(s3c", "(", "s3c")]
	[InlineData("s3c", "", "s3c")]
	[InlineData("_s3", "_s3", "")]
	[InlineData("ab s3cretx", "ab s3cretx", "")]
	public void ScrubHoldingTail_HoldsFromTheEarliestBeginningOfASecret(string text, string released, string held)
	{
		// Arrange
		SecretSet secrets = new(null, null, ["login-p4ssword", "s3cret", "!pw!", "abcdefgh", "cdexxxxx"]);

		// Act
		string actual = secrets.ScrubHoldingTail(text, out string actualHeld);

		// Assert
		Assert.Equal(released, actual);
		Assert.Equal(held, actualHeld);
	}

	/// <summary>
	/// Verifies that a piece that starts inside a word counts as a word boundary: a short secret there is masked, which masks more than the whole text would and releases nothing of a secret.
	/// </summary>
	[Fact]
	public void Push_WithAPieceThatStartsInsideAWord_MasksAShortSecretAtItsStart()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(_secrets).OpenStream();

		// Act
		string released = Run(stream, ["x", "s3cret."]);

		// Assert
		Assert.Equal($"x{MASK}.", released);
	}

	/// <summary>
	/// Verifies that a completed stream keeps nothing of what it held: the text that follows is read on its own.
	/// </summary>
	[Fact]
	public void Push_AfterComplete_StartsFromNothing()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(_secrets).OpenStream();
		string before = Run(stream, ["login-p4"]);

		// Act
		string after = Run(stream, ["ssword."]);

		// Assert
		Assert.Equal(MASK, before);
		Assert.Equal("ssword.", after);
	}

	/// <summary>
	/// Verifies that repeats of a secret that only touch are not held together: the complete ones are released, as one mask, and only the last stays held.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithBackToBackRepeats_HoldsOnlyTheLast()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		string released = secrets.ScrubHoldingTail("login-p4sswordlogin-p4sswordlogin-p4ssword", out string held);

		// Assert
		Assert.Equal(MASK, released);
		Assert.Equal("login-p4ssword", held);
		Assert.Equal(MASK, secrets.Scrub("login-p4sswordlogin-p4sswordlogin-p4ssword"));
	}

	// Pushes the pieces and completes, so that the stream is left empty.
	private static string Run(SecretMaskStream stream, IEnumerable<string> pieces) => string.Concat(pieces.Select(stream.Push)) + stream.Complete();

	// Occurrences that touch are one mask in the whole text and can be one mask each when they are released apart.
	private static string Joined(string masked)
	{
		while (masked.Contains(MASK + MASK, StringComparison.Ordinal))
		{
			masked = masked.Replace(MASK + MASK, MASK, StringComparison.Ordinal);
		}

		return masked;
	}
}
