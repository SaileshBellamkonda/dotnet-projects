// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

public sealed partial class SecretMaskingTests
{
	/// <summary>
	/// Verifies that a secret that is split across two pieces is held back by the first and masked whole by the second.
	/// </summary>
	[Fact]
	public void Push_WithASecretSplitAcrossTwoChunks_MasksItWhole()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		SecretMaskStream stream = masker.OpenStream();

		// Act
		string first = stream.Push("abc login-p4");
		bool heldAfterFirst = stream.HasHeldText;
		string second = stream.Push("ssword xyz");

		// Assert
		Assert.Equal("abc ", first);
		Assert.True(heldAfterFirst);
		Assert.Equal($"{MASK} xyz", second);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, stream.Complete());
	}

	/// <summary>
	/// Verifies that text that cannot be the beginning of a secret, a device prompt for example, is released at once and nothing is held.
	/// </summary>
	[Fact]
	public void Push_WithTextThatCannotStartASecret_ReleasesItAtOnce()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword", "s3cret"]).OpenStream();

		// Act
		string prompt = stream.Push("router# ");
		string output = stream.Push("show version\nIOS 15.2\nrouter# ");

		// Assert
		Assert.Equal("router# ", prompt);
		Assert.Equal("show version\nIOS 15.2\nrouter# ", output);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that a complete short secret at the end of a piece is held until the next piece decides whether it stands alone.
	/// </summary>
	[Fact]
	public void Push_WithACompleteShortSecretAtTheEnd_HoldsItUntilTheNextChunkDecides()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["abc"]).OpenStream();

		// Act
		string first = stream.Push("the abc");
		string continued = stream.Push("d is a word");
		string alone = stream.Push("see abc");
		string ended = stream.Push(" now");

		// Assert
		Assert.Equal("the ", first);
		Assert.Equal("abcd is a word", continued);
		Assert.Equal("see ", alone);
		Assert.Equal($"{MASK} now", ended);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that an empty piece releases nothing new and keeps what is held.
	/// </summary>
	[Fact]
	public void Push_WithAnEmptyChunk_ReleasesNothingAndKeepsTheHeldText()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		string beforeAnythingIsHeld = stream.Push(string.Empty);
		_ = stream.Push("typed login-p4");

		// Act
		string released = stream.Push(string.Empty);

		// Assert
		Assert.Equal(string.Empty, beforeAnythingIsHeld);
		Assert.Equal(string.Empty, released);
		Assert.True(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that completing the stream masks the held ending whole, because the head of a secret must not be recorded, and that the stream starts empty again.
	/// </summary>
	[Fact]
	public void Complete_WithAHeldEnding_MasksItWholeAndStartsEmptyAgain()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		string released = stream.Push("see login-p4");

		// Act
		string rest = stream.Complete();
		string again = stream.Complete();

		// Assert
		Assert.Equal("see ", released);
		Assert.Equal(MASK, rest);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, again);
	}

	/// <summary>
	/// Verifies that a prompt that is itself the beginning of a secret is held (masked too much, never too little) and masked when the stream is completed.
	/// </summary>
	[Fact]
	public void Push_WithAPromptThatBeginsASecret_HoldsItUntilTheStreamIsCompleted()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["router-p4ssword"]).OpenStream();

		// Act
		string released = stream.Push("router-");
		string rest = stream.Complete();

		// Assert
		Assert.Equal(string.Empty, released);
		Assert.Equal(MASK, rest);
	}

	/// <summary>
	/// Verifies that completing a stream that holds nothing releases nothing.
	/// </summary>
	[Fact]
	public void Complete_WithNothingHeld_ReturnsEmpty()
	{
		// Arrange
		SecretMaskStream stream = new SecretMasker(["login-p4ssword"]).OpenStream();
		_ = stream.Push("clean text");

		// Act
		string rest = stream.Complete();

		// Assert
		Assert.Equal(string.Empty, rest);
		Assert.False(stream.HasHeldText);
	}

	/// <summary>
	/// Verifies that a stream of a masker without secrets never holds anything.
	/// </summary>
	[Fact]
	public void OpenStream_FromAnEmptyMasker_ReleasesEverythingAndHoldsNothing()
	{
		// Arrange
		SecretMaskStream stream = SecretMasker.Empty.OpenStream();

		// Act
		string released = stream.Push("anything at all");

		// Assert
		Assert.Equal("anything at all", released);
		Assert.False(stream.HasHeldText);
		Assert.Equal(string.Empty, stream.Complete());
	}

	/// <summary>
	/// Verifies that the streams of one masker do not share the held text.
	/// </summary>
	[Fact]
	public void OpenStream_Twice_GivesStreamsThatKeepSeparateState()
	{
		// Arrange
		SecretMasker masker = new(["login-p4ssword"]);
		SecretMaskStream first = masker.OpenStream();
		SecretMaskStream second = masker.OpenStream();

		// Act
		_ = first.Push("typed login-p4");
		string fromSecond = second.Push("ssword");

		// Assert
		Assert.True(first.HasHeldText);
		Assert.False(second.HasHeldText);
		Assert.Equal("ssword", fromSecond);
	}

	/// <summary>
	/// Verifies that cutting a text into two pieces anywhere gives the same text as masking it whole, once the stream is completed: no cut leaks a part of a secret and no cut changes what is masked.
	/// </summary>
	/// <param name="cut">The position of the cut.</param>
	[Theory]
	[MemberData(nameof(CutPositions))]
	public void Push_WithTheTextCutAnywhere_GivesWhatMaskGivesForTheWhole(int cut)
	{
		// Arrange
		const string Text = "user typed login-p4ssword, then s3cret and s3crets; abc table abc";
		SecretMasker masker = new(["login-p4ssword", "s3cret", "abc"]);
		SecretMaskStream stream = masker.OpenStream();

		// Act
		string first = stream.Push(Text[..cut]);
		string second = stream.Push(Text[cut..]);
		string rest = stream.Complete();

		// Assert
		Assert.Equal(masker.Mask(Text), first + second + rest);
	}

	/// <summary>
	/// Gets every position at which the text of the cut test can be cut.
	/// </summary>
	public static TheoryData<int> CutPositions() => [.. Enumerable.Range(0, 66)];
}
