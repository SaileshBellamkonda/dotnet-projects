// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the scrubber for a stream: the text of a session arrives read by read, a secret can be cut by the end of a read, and the end of a read that could still be the beginning of a secret is held back.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretScrubberStreamTests
{
	private const string MASK = SecretSet.MASK;

	/// <summary>
	/// Verifies that a secret cut by the end of a read is held back and masked whole when the next read completes it.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithASecretSplitAcrossTwoPieces_HoldsTheHeadAndMasksTheWhole()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		string first = secrets.ScrubHoldingTail("abc login-p4", out string held);
		string second = secrets.ScrubHoldingTail(held + "ssword xyz", out string heldAfter);

		// Assert
		Assert.Equal("abc ", first);
		Assert.Equal("login-p4", held);
		Assert.Equal($"{MASK} xyz", second);
		Assert.Equal(string.Empty, heldAfter);
	}

	/// <summary>
	/// Verifies that text that cannot be the beginning of a secret is released at once.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithTextThatCannotStartASecret_ReleasesEverything()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", "s3cret");

		// Act
		string released = secrets.ScrubHoldingTail("router# show version\nIOS 15.2", out string held);

		// Assert
		Assert.Equal("router# show version\nIOS 15.2", released);
		Assert.Equal(string.Empty, held);
	}

	/// <summary>
	/// Verifies that a complete short secret at the end of a piece is held: the next piece can continue the word, in which case it is not the secret.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithACompleteShortSecretAtTheEnd_HoldsItUntilTheNextPieceDecides()
	{
		// Arrange
		SecretSet secrets = new("abc", null);

		// Act
		string first = secrets.ScrubHoldingTail("the abc", out string held);
		string continued = secrets.ScrubHoldingTail(held + "d is a word", out string heldAfterWord);
		string alone = secrets.ScrubHoldingTail("see abc", out string heldAlone);
		string ended = secrets.ScrubHoldingTail(heldAlone + " now", out string heldAfterEnd);

		// Assert
		Assert.Equal("the ", first);
		Assert.Equal("abc", held);
		Assert.Equal("abcd is a word", continued);
		Assert.Equal(string.Empty, heldAfterWord);
		Assert.Equal("see ", alone);
		Assert.Equal($"{MASK} now", ended);
		Assert.Equal(string.Empty, heldAfterEnd);
	}

	/// <summary>
	/// Verifies that the end of a word that merely ends in the first letters of a short secret is released: a short secret begins a token only at a word boundary.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithAShortSecretPrefixInsideAWord_ReleasesIt()
	{
		// Arrange
		SecretSet secrets = new("s3cret", null);

		// Act
		string inside = secrets.ScrubHoldingTail("value xs3c", out string heldInside);
		string boundary = secrets.ScrubHoldingTail("value s3c", out string heldBoundary);

		// Assert
		Assert.Equal("value xs3c", inside);
		Assert.Equal(string.Empty, heldInside);
		Assert.Equal("value ", boundary);
		Assert.Equal("s3c", heldBoundary);
	}

	/// <summary>
	/// Verifies that a long secret is held from its first letters wherever they stand, because a long secret is masked inside a word too.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithALongSecretPrefixInsideAWord_HoldsIt()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		string released = secrets.ScrubHoldingTail("xlogin-p4", out string held);

		// Assert
		Assert.Equal("x", released);
		Assert.Equal("login-p4", held);
	}

	/// <summary>
	/// Verifies that secrets that overlap are masked as one run, whatever the split, and that no head of the run is released while the rest is held.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithOverlappingSecrets_NeverReleasesTheHeadOfARun()
	{
		// Arrange
		SecretSet secrets = new("password1", "word1234");

		// Act
		string first = secrets.ScrubHoldingTail("say password1", out string held);
		string second = secrets.ScrubHoldingTail(held + "234 end", out string heldAfter);

		// Assert
		Assert.Equal("say ", first);
		Assert.Equal("password1", held);
		Assert.Equal($"{MASK} end", second);
		Assert.Equal(string.Empty, heldAfter);
	}

	/// <summary>
	/// Verifies that the cut moves back to the start of an occurrence that spans it, so the occurrence is held whole.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithAnOccurrenceThatSpansTheCut_HoldsTheWholeOccurrence()
	{
		// Arrange
		SecretSet secrets = new("abcdefgh", "efghij12");

		// Act
		string released = secrets.ScrubHoldingTail("x abcdefghij", out string held);

		// Assert
		Assert.Equal("x ", released);
		Assert.Equal("abcdefghij", held);
	}

	/// <summary>
	/// Verifies that a set without secrets releases everything and holds nothing.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithoutSecrets_ReleasesEverything()
	{
		// Arrange
		SecretSet secrets = new(null, null);

		// Act
		string released = secrets.ScrubHoldingTail("anything at all", out string held);

		// Assert
		Assert.Equal("anything at all", released);
		Assert.Equal(string.Empty, held);
	}

	/// <summary>
	/// Verifies that an empty piece releases nothing and holds nothing.
	/// </summary>
	[Fact]
	public void ScrubHoldingTail_WithAnEmptyPiece_ReturnsEmpty()
	{
		// Arrange
		SecretSet secrets = new("login-p4ssword", null);

		// Act
		string released = secrets.ScrubHoldingTail(string.Empty, out string held);

		// Assert
		Assert.Equal(string.Empty, released);
		Assert.Equal(string.Empty, held);
	}

	/// <summary>
	/// Verifies that cutting a text into two pieces anywhere gives the same text as scrubbing it whole, once the second piece ends the stream: no cut leaks a part of a secret and no cut changes what is masked.
	/// </summary>
	/// <param name="cut">The position of the cut.</param>
	[Theory]
	[MemberData(nameof(CutPositions))]
	public void ScrubHoldingTail_WithTheTextCutAnywhere_GivesWhatScrubGivesForTheWhole(int cut)
	{
		// Arrange
		const string Text = "user typed login-p4ssword, then s3cret and s3crets; abc table abc";
		SecretSet secrets = new("login-p4ssword", "s3cret", ["abc"]);

		// Act
		string first = secrets.ScrubHoldingTail(Text[..cut], out string held);
		string second = secrets.ScrubHoldingTail(held + Text[cut..], out string heldAtTheEnd);

		// Assert
		Assert.Equal(secrets.Scrub(Text), first + second + (heldAtTheEnd.Length > 0 ? secrets.Scrub(heldAtTheEnd) : string.Empty));
	}

	/// <summary>
	/// Gets every position at which the text of the cut test can be cut.
	/// </summary>
	public static TheoryData<int> CutPositions() => [.. Enumerable.Range(0, 66)];
}
