// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the edges of the VRPv8 commit: how the reply of the device is judged, which comments are written or refused, and how long the commit waits for the prompt.
/// </summary>
/// <remarks>
/// The reply to the commit line is replaced by the text under test, with its echo and the prompt, so a failure is a verdict on the text and never a read timeout of the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiVrpv8CommitEdgeTests
{
	private const string SYSTEM_VIEW_PROMPT = "[~HUAWEI]";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the comments that are written as given inside the quotes.</summary>
	public static TheoryData<string> AcceptedComments =>
	[
		" ",
		"it's",
		"caf\u00E9",
		"[JIRA-1]",
		"a|b",
		"$HOME",
		"a\u2028b",
		new string('c', 1000),
	];

	/// <summary>Gets the comments that are refused before anything is written.</summary>
	public static TheoryData<string> RefusedComments =>
	[
		"a\tb",
		"a\0b",
		"a\u007Fb",
		"say \"hi\"",
		"back\\slash",
		"why?",
		"a\rb",
		"a\nb",
	];

	#region Verdict

	/// <summary>
	/// Verifies that a reply that has a line starting with <c>Error:</c> is a refused commit that carries the reply in its output, whatever else the device prints.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyHasAnErrorLine_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		Reply(transport, "Error: the configuration could not be applied.", "[*HUAWEI]");

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.Equal("commit", exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.False(string.IsNullOrEmpty(exception.MatchedError));
		Assert.Contains(exception.MatchedError, exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("applied", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies which replies are a success: warnings and notes do not matter, nor does the kind of prompt that returns, and a line that starts with the error word in lower case is not an
	/// error line.
	/// </summary>
	/// <param name="lines">The lines the device prints after the echo, with the prompt as the last one.</param>
	[Theory]
	[InlineData("Warning: the configuration takes effect after a restart.\r\n<HUAWEI>")]
	[InlineData("Info: the commit was done.\r\n[~HUAWEI]")]
	[InlineData("[~HUAWEI]")]
	[InlineData("<HUAWEI>")]
	[InlineData("HRP_M<HUAWEI>")]
	[InlineData("<~HUAWEI>")]
	[InlineData("error: this lower-case line is not an error line.\r\n[~HUAWEI]")]
	public async Task CommitAsync_WhenThePromptReturnsWithoutAnErrorLine_Succeeds(string lines)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		Reply(transport, string.Empty, lines);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.False(string.IsNullOrEmpty(output));
		Assert.Contains("return\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that blanks in front of the error word do not hide a refusal: the matched text ends with the error word, and the wording after it takes no part in the verdict.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheErrorLineIsIndented_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		Reply(transport, "    Error: no reason is given.", SYSTEM_VIEW_PROMPT);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.False(string.IsNullOrEmpty(exception.MatchedError));
		Assert.EndsWith("Error:", exception.MatchedError, StringComparison.Ordinal);
		Assert.Contains("no reason is given", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("no reason", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Waiting

	/// <summary>
	/// Verifies that the prompt after the commit is waited for up to 120 seconds from the commit line: a prompt at 100, 119 or 120 seconds is a success, whatever the read timeout.
	/// </summary>
	/// <param name="seconds">The time between the commit line and the prompt.</param>
	[Theory]
	[InlineData(100)]
	[InlineData(119)]
	[InlineData(120)]
	public async Task CommitAsync_WhenThePromptReturnsWithinTheBound_Succeeds(int seconds)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		ReplyAfter(transport, SYSTEM_VIEW_PROMPT, TimeSpan.FromSeconds(seconds));

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.False(string.IsNullOrEmpty(output));
	}

	/// <summary>
	/// Verifies that a prompt that returns after 121 seconds is an unknown outcome that wraps the read timeout.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenThePromptReturnsAfterTheBound_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		ReplyAfter(transport, SYSTEM_VIEW_PROMPT, TimeSpan.FromSeconds(121));

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a commit that is echoed but never answered ends as an unknown outcome after the bound of 120 seconds.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheCommitIsEchoedButNeverAnswered_ThrowsDeviceCommitOutcomeUnknownExceptionAfterTheBound()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		transport.On("commit\n", "commit\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(119), TimeSpan.FromSeconds(125));
	}

	/// <summary>
	/// Verifies that a commit that is not even echoed ends as an unknown outcome after about ten seconds.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheCommitIsNotEchoed_ThrowsDeviceCommitOutcomeUnknownExceptionAfterTheEchoWait()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		transport.On("commit\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(14));
	}

	#endregion

	#region Comments

	/// <summary>
	/// Verifies that these comments are written as given inside the quotes: white space only, an apostrophe, non-ASCII text, square brackets, a bar, a dollar sign, the Unicode line
	/// separator and a comment of 1,000 characters.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(AcceptedComments))]
	public async Task CommitAsync_WithAnAcceptedComment_WritesItQuoted(string comment)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		await session.CommitAsync(comment, Ct);

		// Assert
		Assert.Contains($"commit description \"{comment}\"\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that an empty comment is the same as none.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnEmptyComment_WritesThePlainCommit()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		await session.CommitAsync(string.Empty, Ct);

		// Assert
		Assert.Contains("commit\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a comment with a control character, a quote, a backslash or a question mark is refused as an invalid argument before anything is written, without echoing the comment.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(RefusedComments))]
	public async Task CommitAsync_WithARefusedComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.DoesNotContain(comment, exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	#endregion

	/// <summary>Makes the device answer the commit line with the given text.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="line">The line the device prints after the echo; an empty text prints none.</param>
	/// <param name="prompt">The prompt, possibly after more lines.</param>
	private static void Reply(ScriptedDeviceTransport transport, string line, string prompt) =>
		transport.On("commit\n", "commit\r\n" + (line.Length == 0 ? string.Empty : line + "\r\n") + prompt);

	/// <summary>Makes the device echo the commit line at once and print the prompt after a delay.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="prompt">The prompt.</param>
	/// <param name="delay">The time between the commit line and the prompt.</param>
	private static void ReplyAfter(ScriptedDeviceTransport transport, string prompt, TimeSpan delay) =>
		transport.On("commit\n", [new ScriptChunk("commit\r\n"), new ScriptChunk(prompt, delay)]);
}
