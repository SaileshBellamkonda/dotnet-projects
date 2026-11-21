// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region Secrets and the diff

	private const string RECORDED_SECRET = "pa55word-AAAA";

	private const string WRITTEN_SECRET = "other-secret-BB";

	/// <summary>
	/// Verifies that a recording that was made with the secrets masked matches a session that writes them, in every mode, and that what the transport lists as written is masked: the masker of the connection masks the text of the session before it is compared and listed.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="recorded">The recorded line, with the mask where the secret was.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict, "enable ********\n")]
	[InlineData(ReplayMode.Tolerant, "enable ********\n")]
	[InlineData(ReplayMode.Fuzzy, "enable ********\n")]
	[InlineData(ReplayMode.Fuzzy, "enable \\*{8}\n")]
	public async Task WriteAsync_ASecretWhereTheRecordingHoldsTheMask_MatchesAndIsListedMasked(ReplayMode mode, string recorded)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, recorded), R(20, "ok\r\n")], Masking(RECORDED_SECRET));

		// Act
		string answer = await SayAsync(transport, "enable " + RECORDED_SECRET + "\n");

		// Assert
		Assert.Equal("ok\r\n", answer);
		Assert.Equal(["enable ********\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a recording that holds the secret in the clear also matches the session that writes it, because the recorded text is masked with the same masker before it is compared (in every mode: a fuzzy template is made from the masked text).
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict)]
	[InlineData(ReplayMode.Tolerant)]
	[InlineData(ReplayMode.Fuzzy)]
	public async Task WriteAsync_ASecretWhereTheRecordingHoldsItInTheClear_Matches(ReplayMode mode)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, "enable " + RECORDED_SECRET + "\n"), R(20, "ok\r\n")], Masking(RECORDED_SECRET));

		// Act
		string answer = await SayAsync(transport, "enable " + RECORDED_SECRET + "\n");

		// Assert
		Assert.Equal("ok\r\n", answer);
	}

	/// <summary>
	/// Verifies that the diff holds no secret from either side: a secret in the recorded line and another in the written line, both known to the masker, appear as the mask, and the diff is exactly the text that these literals describe.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithASecretOnBothSides_ShowsOnlyTheMaskInTheDiff()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "login " + RECORDED_SECRET + " now\n")], Masking(RECORDED_SECRET, WRITTEN_SECRET));

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "login " + WRITTEN_SECRET + " later\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: login ******** now\n+ actual:   login ******** later\n  first difference at line 1, column 16", mismatch.Message);
		Assert.DoesNotContain(RECORDED_SECRET, mismatch.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(WRITTEN_SECRET, mismatch.Message, StringComparison.Ordinal);
		AssertCarriesNoneOf(mismatch, RECORDED_SECRET, WRITTEN_SECRET);
	}

	/// <summary>
	/// Verifies that the diff of the other modes holds no secret either: the written line of a mismatch in fuzzy mode and the normalized lines of tolerant mode show the mask.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="recorded">The recorded line.</param>
	/// <param name="expected">The expected diff.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Tolerant, "login pa55word-AAAA now\n", "Replay mismatch (tolerant mode); writes accepted so far: 0.\n- expected: login ******** now\n+ actual:   login ******** later\n  first difference at line 1, column 16")]
	[InlineData(ReplayMode.Fuzzy, "login pa55word-AAAA now\n", "Replay mismatch (fuzzy mode); writes accepted so far: 0.\n+ actual:   login ******** later\n  no recorded line matches it; recorded lines left unused: 1 of 1.")]
	public async Task WriteAsync_WithASecretInTheWrittenLine_ShowsOnlyTheMaskInTheDiffOfTheOtherModes(ReplayMode mode, string recorded, string expected)
	{
		// Arrange
		ReplayTransport transport = Open(mode, [W(10, recorded)], Masking(RECORDED_SECRET, WRITTEN_SECRET));

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "login " + WRITTEN_SECRET + " later\n");

		// Assert
		Assert.Equal(expected, mismatch.Message);
		AssertCarriesNoneOf(mismatch, RECORDED_SECRET, WRITTEN_SECRET);
	}

	/// <summary>
	/// Verifies that the diff also masks what the masker of the connection does not know but the rules for the secrets of a device configuration do (the community string of an SNMP command), on the recorded and on the written side.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithAConfigurationSecretTheMaskerDoesNotKnow_MasksItInTheDiff()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "snmp-server community s3cr3tCommunityA RO\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "snmp-server community s3cr3tCommunityA RW\n");

		// Assert
		Assert.DoesNotContain("s3cr3tCommunityA", mismatch.Message, StringComparison.Ordinal);
		AssertCarriesNoneOf(mismatch, "s3cr3tCommunityA");
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: snmp-server community <redacted> RO\n+ actual:   snmp-server community <redacted> RW\n  first difference at line 1, column 41", mismatch.Message);
	}

	/// <summary>
	/// Verifies that the diff names neither the session nor the device type of the recording, and that control characters are written as escapes: a tab, an escape character, a control character, the delete character and a carriage return that the strict comparison keeps.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithControlCharacters_ShowsEscapesAndNamesNeitherTheSessionNorTheDeviceType()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "x\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "x\ty\u001bz\u0001w\u007f\r\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: x\n+ actual:   x\\ty\\ez\\x01w\\x7F\\r\n  first difference at line 1, column 2", mismatch.Message);
		Assert.DoesNotContain("0f8fad5b", mismatch.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("generic", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line of the diff is cut at one hundred characters, with a mark that says so, and a line of exactly that length is not.
	/// </summary>
	/// <param name="length">The length of the written line.</param>
	/// <param name="expectedLine">The line that the diff is expected to show.</param>
	[Theory]
	[InlineData(100, "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB")]
	[InlineData(101, "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB...")]
	public async Task WriteAsync_WithALongLine_CutsTheLineOfTheDiffAtOneHundredCharacters(int length, string expectedLine)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, new string('B', length) + "\n");

		// Assert
		Assert.Contains("\n+ actual:   " + expectedLine + "\n", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a backslash in a line of the diff is written as two, so that a backslash and the letter <c>t</c> in the text cannot be taken for a tab.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithABackslash_ShowsItEscapedInTheDiff()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "x\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "a\\tb\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: x\n+ actual:   a\\\\tb\n  first difference at line 1, column 1", mismatch.Message);
	}

	/// <summary>
	/// Verifies that a line of the diff is masked before it is cut, and not cut and then masked: a community string in quotes whose closing quote lies beyond the hundredth character is masked whole by the rule for it; cut first, the rule could not see the closing quote, would take the
	/// first word for the string and leave the others in the diff.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithAConfigurationSecretAcrossTheCutOfTheDiff_MasksItBeforeCuttingTheLine()
	{
		// Arrange
		string[] words = ["first-AAAA", "second-BBBB", "third-CCCC", "fourth-DDDD", "fifth-EEEE", "sixth-FFFF", "seventh-GGGG", "eighth-HHHH"];
		string recorded = "snmp-server community \"" + string.Join(' ', words) + "\" RO\n";
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, recorded)]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, recorded.Replace(" RO\n", " RW\n", StringComparison.Ordinal));

		// Assert
		Assert.True(recorded.IndexOf("seventh-GGGG", StringComparison.Ordinal) < 100 && recorded.IndexOf('"', 23 + 1) > 100, "The test line has to cross the cut.");
		Assert.Contains("\n- expected: snmp-server community <redacted> RO\n+ actual:   snmp-server community <redacted> RW\n", mismatch.Message, StringComparison.Ordinal);
		AssertCarriesNoneOf(mismatch, words);
	}

	/// <summary>
	/// Verifies a limit that is known: a secret that the session writes in two calls is masked in neither, because each call is masked on its own (as the recorder masks each write on its own), so it is not the mask that the recording holds and the write is a mismatch.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ASecretCutIntoTwoCalls_IsNotMaskedAsOneAndIsAMismatch()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "enable ********\n"), R(20, "ok\r\n")], Masking(RECORDED_SECRET));

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "enable " + RECORDED_SECRET[..6]);
		ReplayMismatchException again = await MismatchOfAsync(transport, RECORDED_SECRET[6..] + "\n");

		// Assert
		Assert.StartsWith("Replay mismatch (strict mode); writes accepted so far: 0.\n", mismatch.Message, StringComparison.Ordinal);
		Assert.Same(mismatch, again);
		Assert.Empty(transport.Writes);
	}

	/// <summary>
	/// Verifies that the mask in a recorded line is matched as the text it is in fuzzy mode, whether or not the masker holds a secret: a recording made with the secrets masked loads (the eight asterisks are not read as quantifiers) and a session that writes the mask matches, while eight other characters do not.
	/// </summary>
	/// <param name="written">The line that the session writes.</param>
	/// <param name="matches"><see langword="true"/> when the line is expected to match.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("enable ********\n", true)]
	[InlineData("enable xxxxxxxx\n", false)]
	[InlineData("enable *******\n", false)]
	[InlineData("enable *********\n", false)]
	public async Task WriteAsync_TheMaskInARecordedLineOfFuzzyMode_IsMatchedAsTheTextItIs(string written, bool matches)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "enable ********\n"), R(20, "ok\r\n")]);

		// Act
		if (matches)
		{
			string answer = await SayAsync(transport, written);
			Assert.Equal("ok\r\n", answer);
			return;
		}

		// Assert
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, written);
		Assert.Equal(ReplayMode.Fuzzy, mismatch.Mode);
	}

	/// <summary>
	/// Verifies that a line of a fuzzy recording that holds a secret in the clear is masked before it is turned into a template, so it matches the masked write of the session and nothing of the secret is left in a template, with a pattern around the secret kept as a pattern.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AFuzzyLineWithTheSecretInTheClearAndAPattern_MatchesTheMaskedWrite()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Fuzzy, [W(10, "enable " + RECORDED_SECRET + " level \\d+\n"), R(20, "ok\r\n")], Masking(RECORDED_SECRET));

		// Act
		string answer = await SayAsync(transport, "enable " + RECORDED_SECRET + " level 15\n");

		// Assert
		Assert.Equal("ok\r\n", answer);
		Assert.Equal(["enable ******** level 15\n"], transport.Writes);
	}

	#endregion
}
