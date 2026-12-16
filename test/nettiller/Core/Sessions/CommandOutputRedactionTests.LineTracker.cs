// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Terminal control characters

	/// <summary>
	/// Verifies that the echo of a sent line is found when control characters split it behind a prompt.
	/// </summary>
	[Fact]
	public async Task AnEchoThatControlCharactersSplit_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(["kk abc"]);

		// Act
		string echoed = context.Emit("r#k\u001b[0mk abc\r\n");

		// Assert
		Assert.Equal("<redacted>\r\n", echoed);
	}

	/// <summary>
	/// Verifies what the tracker of raw lines takes for a line that a lone carriage return splits: every part of it, across chunks, and nothing of a line that only line ends end.
	/// </summary>
	[Fact]
	public void RawLineTracker_HidesWhatFollowsALoneReturn()
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("password \rhun");
		tracker.Scan("ter2\r\nhostname r1\r\r\n\n\rafter line end\r");
		tracker.Scan("\nend\rtail");

		// Assert
		Assert.True(Hidden(tracker, "hunter2"));
		Assert.True(Hidden(tracker, "tail"));
		Assert.False(Hidden(tracker, "hostname r1"));
		Assert.False(Hidden(tracker, "after line end"));
		Assert.True(Hidden(tracker, "password"));
		Assert.True(Hidden(tracker, "end"));
		Assert.False(Hidden(tracker, "   "));
		tracker.Forget();
		Assert.False(tracker.Any);
	}

	/// <summary>
	/// Verifies that every part of a split line is hidden, that a line with a sequence that can rewrite it is hidden in whatever form a part of it is handed out, and that the parts of a split line are not recognised in another order, while a line that only changes colours is not hidden.
	/// </summary>
	[Fact]
	public void RawLineTracker_HidesEveryPartOfALineThatIsSplitOrCanBeRewritten()
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("split one\rsplit two\r\nabc\u001b[5Gdef ghi\r\n\u001b[1mcoloured\u001b[0m\r\n");

		// Assert
		Assert.True(Hidden(tracker, "split one"));
		Assert.True(Hidden(tracker, "split two"));
		Assert.False(Hidden(tracker, "two split"));
		Assert.True(Hidden(tracker, "abcdef"));
		Assert.True(Hidden(tracker, "ghi"));
		Assert.True(Hidden(tracker, "def\u001b[0m ghi\r"));
		Assert.False(Hidden(tracker, "coloured"));
		Assert.False(Hidden(tracker, "hi abc"));
	}

	/// <summary>
	/// Verifies that the tracker says it no longer knows what was rewritten when a piece of a split line is longer than it keeps: a cut piece would match no line, so every line has to count.
	/// </summary>
	/// <param name="length">The length of the piece that follows the lone return.</param>
	/// <param name="overflows">Whether the tracker has to give up.</param>
	[Theory]
	[InlineData(65536, false)]
	[InlineData(65537, true)]
	public void RawLineTracker_APieceLongerThanItKeeps_Overflows(int length, bool overflows)
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("password \r" + new string('v', length));
		bool whileOpen = tracker.Overflowed;
		tracker.Scan("\n");

		// Assert
		Assert.Equal(overflows, whileOpen);
		Assert.Equal(overflows, tracker.Overflowed);
	}

	/// <summary>
	/// Verifies that a line that is too long to keep matters only when something in it can rewrite it.
	/// </summary>
	[Fact]
	public void RawLineTracker_ALongLine_OverflowsOnlyWhenItCanBeRewritten()
	{
		// Arrange
		RawLineTracker plain = new();
		RawLineTracker rewritten = new();

		// Act
		plain.Scan(new string('v', 70000) + "\r\n");
		rewritten.Scan(new string('v', 70000) + "\b\r\n");

		// Assert
		Assert.False(plain.Overflowed);
		Assert.False(plain.Any);
		Assert.True(rewritten.Overflowed);
	}

	/// <summary>
	/// Verifies that the tracker gives up when more lines were rewritten, or more text, than it keeps, and starts afresh once it is told to forget.
	/// </summary>
	/// <param name="lines">The number of rewritten lines.</param>
	/// <param name="width">The number of characters of each line.</param>
	/// <param name="overflows">Whether the tracker has to give up.</param>
	[Theory]
	[InlineData(4096, 4, false)]
	[InlineData(4097, 4, true)]
	[InlineData(16, 65000, false)]
	[InlineData(17, 65000, true)]
	public void RawLineTracker_MoreThanItKeeps_Overflows(int lines, int width, bool overflows)
	{
		// Arrange
		RawLineTracker tracker = new();
		string line = new string('v', width) + "\b\r\n";

		// Act
		for (int index = 0; index < lines; index++)
		{
			tracker.Scan(line);
		}

		bool overflowed = tracker.Overflowed;
		tracker.Forget();

		// Assert
		Assert.Equal(overflows, overflowed);
		Assert.False(tracker.Any);
	}

	/// <summary>
	/// Verifies that a secret of the session that the engine masks in what it hands out does not stop a rewritten line from being recognised.
	/// </summary>
	[Fact]
	public void RawLineTracker_ARewrittenLineWithASecretOfTheSession_IsRecognisedMasked()
	{
		// Arrange
		RawLineTracker tracker = new();
		tracker.Scan("one s3cret two\u001b[1G\r\nthr s3\u001b[0mcret four\b\r\n");

		// Act
		IReadOnlyList<string> hidden = tracker.HiddenKeys(static text => text.Replace("s3cret", "********", StringComparison.Ordinal));

		// Assert
		Assert.True(RawLineTracker.Shows(hidden, "one ******** two"));
		Assert.True(RawLineTracker.Shows(hidden, "thr ******** four"));
	}

	private static bool Hidden(RawLineTracker tracker, string line) =>
		RawLineTracker.Shows(tracker.HiddenKeys(static text => text), line);

	#endregion
}
