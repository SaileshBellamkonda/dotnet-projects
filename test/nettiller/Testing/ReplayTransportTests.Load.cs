// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region Loading and arguments

	private const string NOT_CLI = "The recording is not a command-line session, so the replay protocol cannot replay it.";

	private const string TRUNCATED = "The recording ended at its size limit, so the end of the session is missing and it cannot be replayed.";

	private const string EMPTY = "The recording holds no entry, so there is nothing to replay.";

	private const string CUT = "The recording holds a text that was cut when it was written, so it cannot be replayed.";

	private const string AFTER_CLOSE = "The recording holds entries after the close of its session, so it cannot be replayed.";

	private const string OFFSET = "The recording holds an entry whose time is outside the first 24 hours of the session, so it cannot be replayed.";

	private static readonly TimeSpan _dayAndATick = TimeSpan.FromHours(24) + TimeSpan.FromTicks(1);

	private static TranscriptEntry At(TimeSpan offset, TranscriptDirection direction, string? text) => new(offset, direction, text);

	private static TranscriptEntry Cut(TranscriptDirection direction) => new(TimeSpan.FromMilliseconds(5), direction, "cut te") { OriginalLength = 400 };

	/// <summary>Builds the recording that a row of <see cref="Constructor_WithARecordingThatCannotBeReplayed_RefusesItWithAFixedMessage"/> names.</summary>
	private static SessionRecording RefusedRecording(string key) => key switch
	{
		"empty" => Recording([]),
		"rpc" => Recording([W(10, "a\n")], TranscriptKind.Rpc),
		"truncated" => Recording([W(10, "a\n")], truncated: true),
		"cut-read" => Recording([R(0, "ok"), Cut(TranscriptDirection.Read)]),
		"cut-write" => Recording([Cut(TranscriptDirection.Write)]),
		"after-close-read" => Recording([W(10, "a\n"), Closed(20), R(30, "late")]),
		"after-close-write" => Recording([Closed(20), W(30, "a\n")]),
		"after-close-error" => Recording([Closed(20), Failed(30)]),
		"after-two-closes" => Recording([Closed(20), Closed(30)]),
		"everything-wrong" => Recording([], TranscriptKind.Rpc, truncated: true),
		"truncated-and-empty" => Recording([], truncated: true),
		"cut-before-close" => Recording([Cut(TranscriptDirection.Read), Closed(20), R(30, "late")]),
		"close-before-cut" => Recording([Closed(20), Cut(TranscriptDirection.Read)]),
		"late-read" => Recording([W(10, "a\n"), At(_dayAndATick, TranscriptDirection.Read, "late")]),
		"late-write" => Recording([At(_dayAndATick, TranscriptDirection.Write, "a\n")]),
		"late-close" => Recording([W(10, "a\n"), At(_dayAndATick, TranscriptDirection.Close, null)]),
		"huge-read" => Recording([At(TimeSpan.MaxValue, TranscriptDirection.Read, "x")]),
		"early-read" => Recording([At(TimeSpan.FromTicks(-1), TranscriptDirection.Read, "x")]),
		"negative-write" => Recording([At(TimeSpan.FromHours(-1), TranscriptDirection.Write, "a\n")]),
		"late-before-cut" => Recording([At(_dayAndATick, TranscriptDirection.Read, "x"), Cut(TranscriptDirection.Read)]),
		"cut-before-late" => Recording([Cut(TranscriptDirection.Read), At(_dayAndATick, TranscriptDirection.Read, "x")]),
		"close-before-late" => Recording([Closed(20), At(_dayAndATick, TranscriptDirection.Read, "x")]),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "No such row."),
	};

	/// <summary>
	/// Verifies that a recording that cannot be replayed is refused when the transport is created, with a fixed message that quotes nothing of the recording and that says which fault it is, and that the first fault in the order that the checks run is the one that is reported when a recording has several.
	/// </summary>
	/// <param name="key">The name of the recording.</param>
	/// <param name="expected">The expected message.</param>
	[Theory]
	[InlineData("empty", EMPTY)]
	[InlineData("rpc", NOT_CLI)]
	[InlineData("truncated", TRUNCATED)]
	[InlineData("cut-read", CUT)]
	[InlineData("cut-write", CUT)]
	[InlineData("after-close-read", AFTER_CLOSE)]
	[InlineData("after-close-write", AFTER_CLOSE)]
	[InlineData("after-close-error", AFTER_CLOSE)]
	[InlineData("after-two-closes", AFTER_CLOSE)]
	[InlineData("everything-wrong", NOT_CLI)]
	[InlineData("truncated-and-empty", TRUNCATED)]
	[InlineData("cut-before-close", CUT)]
	[InlineData("close-before-cut", AFTER_CLOSE)]
	[InlineData("late-read", OFFSET)]
	[InlineData("late-write", OFFSET)]
	[InlineData("late-close", OFFSET)]
	[InlineData("huge-read", OFFSET)]
	[InlineData("early-read", OFFSET)]
	[InlineData("negative-write", OFFSET)]
	[InlineData("late-before-cut", OFFSET)]
	[InlineData("cut-before-late", CUT)]
	[InlineData("close-before-late", AFTER_CLOSE)]
	public void Constructor_WithARecordingThatCannotBeReplayed_RefusesItWithAFixedMessage(string key, string expected)
	{
		// Arrange
		SessionRecording recording = RefusedRecording(key);

		// Act
		InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => new ReplayTransport(recording, ReplayMode.Strict, _time, SecretMasker.Empty));

		// Assert
		Assert.Equal(expected, refusal.Message);
	}

	/// <summary>
	/// Verifies that the header of a transcript that names another kind of conversation yields a recording that the replay refuses as not being a command-line session, when it is read with the reader of transcripts and not built by hand.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Constructor_WithARecordingReadFromATranscriptOfAnotherKind_RefusesItAsNotACommandLineSession()
	{
		// Arrange
		string transcript = "{\"schema\":\"goldbull.nettiller.transcript/1\",\"kind\":\"rpc\",\"deviceType\":\"generic\",\"sessionId\":\"0f8fad5bd9cb469fa16570867728950e\",\"segment\":1}\n";
		SessionRecording recording = await TranscriptReader.ReadAsync(new StringReader(transcript), Ct);

		// Act
		InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => new ReplayTransport(recording, ReplayMode.Tolerant, _time, SecretMasker.Empty));

		// Assert
		Assert.Equal(TranscriptKind.Rpc, recording.Session.Kind);
		Assert.Equal(NOT_CLI, refusal.Message);
	}

	/// <summary>
	/// Verifies that a recording whose entry lies exactly twenty-four hours into the session loads, in every mode, and that a transcript that the reader accepts, with an offset as large as it allows (about 29 000 years, a time that would overflow the sum of the clock and the offset), is refused
	/// with the fixed message, so that no replay can overflow a time.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Constructor_WithAnEntryAtTheLimitOfTheOffsetsAndAnEntryBeyondIt_LoadsTheFirstAndRefusesTheSecond()
	{
		// Arrange
		IReadOnlyList<TranscriptEntry> atTheLimit = [R(0, "banner"), At(TimeSpan.FromHours(24), TranscriptDirection.Read, "last")];
		string transcript = "{\"schema\":\"goldbull.nettiller.transcript/1\",\"kind\":\"cli\",\"deviceType\":\"generic\",\"sessionId\":\"0f8fad5bd9cb469fa16570867728950e\",\"segment\":1}\n"
			+ "{\"t\":922337203685477,\"d\":\"read\",\"x\":\"late\"}\n";
		SessionRecording read = await TranscriptReader.ReadAsync(new StringReader(transcript), Ct);

		// Act
		ReplayTransport strict = Open(ReplayMode.Strict, atTheLimit);
		ReplayTransport tolerant = Open(ReplayMode.Tolerant, atTheLimit);
		ReplayTransport fuzzy = Open(ReplayMode.Fuzzy, atTheLimit);
		InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => new ReplayTransport(read, ReplayMode.Tolerant, _time, SecretMasker.Empty));

		// Assert
		Assert.True(strict.IsAlive);
		Assert.True(tolerant.IsAlive);
		Assert.True(fuzzy.IsAlive);
		Assert.Equal(OFFSET, refusal.Message);
	}

	/// <summary>
	/// Verifies that the constructor refuses a <see langword="null"/> argument with an exception that names it, before it looks at anything else.
	/// </summary>
	/// <param name="argument">The index of the argument that is <see langword="null"/>.</param>
	/// <param name="name">The name of the parameter.</param>
	[Theory]
	[InlineData(0, "recording")]
	[InlineData(1, "time")]
	[InlineData(2, "masker")]
	public void Constructor_WithANullArgument_Throws(int argument, string name)
	{
		// Arrange
		SessionRecording? recording = argument == 0 ? null : Recording([W(10, "a\n")]);
		ManualTimeProvider? time = argument == 1 ? null : _time;
		SecretMasker? masker = argument == 2 ? null : SecretMasker.Empty;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new ReplayTransport(recording!, (ReplayMode)99, time!, masker!));

		// Assert
		Assert.Equal(name, failure.ParamName);
	}

	/// <summary>
	/// Verifies that a mode that is not a member of the enumeration and a limit below one are refused with an exception that names the parameter.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <param name="limit">The limit of buffered characters.</param>
	/// <param name="name">The name of the parameter that is expected to be named.</param>
	[Theory]
	[InlineData(3, 10, "mode")]
	[InlineData(-1, 10, "mode")]
	[InlineData(9, 0, "mode")]
	[InlineData(0, 0, "maxBufferedChars")]
	[InlineData(2, -5, "maxBufferedChars")]
	public void Constructor_WithAnArgumentOutOfRange_Throws(int mode, int limit, string name)
	{
		// Arrange
		SessionRecording recording = Recording([W(10, "a\n")]);

		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(() => new ReplayTransport(recording, (ReplayMode)mode, _time, SecretMasker.Empty, limit));

		// Assert
		Assert.Equal(name, failure.ParamName);
	}

	/// <summary>
	/// Verifies that every member of the transport that takes an argument refuses a <see langword="null"/> or a negative one before anything else, also when the transport is disposed or closed, and names the parameter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Members_WithAnInvalidArgument_ThrowBeforeAnythingElse()
	{
		// Arrange
		ReplayTransport disposed = Open(ReplayMode.Strict, [W(10, "a\n")]);
		await disposed.DisposeAsync();
		ReplayTransport closed = Open(ReplayMode.Strict, [W(10, "a\n")]);
		closed.Close();

		// Act
		ArgumentNullException write = await Assert.ThrowsAsync<ArgumentNullException>(async () => await disposed.WriteAsync(null!, Ct));
		ArgumentNullException writeClosed = await Assert.ThrowsAsync<ArgumentNullException>(async () => await closed.WriteAsync(null!, Ct));
		ArgumentNullException emit = Assert.Throws<ArgumentNullException>(() => closed.Emit(null!));
		ArgumentNullException emitAfter = Assert.Throws<ArgumentNullException>(() => closed.EmitAfter(TimeSpan.FromSeconds(-1), null!));
		ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(() => closed.EmitAfter(TimeSpan.FromTicks(-1), "x"));

		// Assert
		Assert.Equal("data", write.ParamName);
		Assert.Equal("data", writeClosed.ParamName);
		Assert.Equal("text", emit.ParamName);
		Assert.Equal("text", emitAfter.ParamName);
		Assert.Equal("delay", negative.ParamName);
	}

	#endregion
}
