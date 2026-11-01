// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the edges of the PAN-OS commit: which virtual system names, comments and option pairs are written or refused, which texts of the job count as success, how long the
/// commit waits for the job, and what happens to configuration mode around it.
/// </summary>
/// <remarks>
/// The job is the scripted one (<see cref="PanosScript"/>) or a reply that replaces it, written with the echo of the commit line, the lines of the job and the configuration prompt, so a
/// failure is a verdict on the text and never a read timeout of the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoPanosCommitEdgeTests
{
	private const string CONFIG_PROMPT = "\r\n[edit]\r\nadmin@PA-VM# ";

	private const string JOB_LINE = "Commit job 42 is in progress. Use Ctrl+C to return to command prompt";

	private const string SUCCESS = "Configuration committed successfully";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the virtual system names that are written as given.</summary>
	public static TheoryData<string> AcceptedVsysNames =>
	[
		"vsys.1",
		"v_s-1",
		"123",
		"1vsys",
		new string('v', 200),
		"excluded",
		"no-vsys",
		"device-and-network",
	];

	/// <summary>Gets the virtual system names that are refused before anything is written.</summary>
	public static TheoryData<string> RefusedVsysNames =>
	[
		"   ",
		"vsys 1",
		"vsys1;",
		"vsys/1",
		"vsys:1",
		"vsys\"1",
		"vsys1\r",
		"vsys1\n",
		"v\u00E9sys",
	];

	/// <summary>Gets the comments that are written as given inside the quotes.</summary>
	public static TheoryData<string> AcceptedComments =>
	[
		" ",
		"it's",
		"caf\u00E9",
		"100% done",
		"$HOME",
		"{a}",
		"{{a}}",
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
		"a\rb",
		"a\nb",
	];

	/// <summary>Gets the results of a job, as the lines after the progress and whether the commit counts as a success.</summary>
	public static TheoryData<string, bool> JobResults => new()
	{
		{ SUCCESS, true },
		{ "configuration committed successfully", true },
		{ "CONFIGURATION COMMITTED SUCCESSFULLY", true },
		{ SUCCESS + " with warnings", true },
		{ "Job result: " + SUCCESS + " (see the log)", true },
		{ "Configuration  committed successfully", false },
		{ "committed successfully", false },
		{ "Configuration committed", false },
		{ "Commit failed\r\nValidation Error:\r\n  rulebase is missing a field", false },
		{ string.Empty, false },
	};

	#region Option pairs

	/// <summary>
	/// Verifies that the partial options are refused without <c>Partial</c>: the device and network scope, the policy and objects scope, the option for no virtual system and a virtual system.
	/// </summary>
	/// <param name="deviceAndNetwork">Whether the device and network scope is named.</param>
	/// <param name="policyAndObjects">Whether the policy and objects scope is named.</param>
	/// <param name="vsys">The virtual system, or <see langword="null"/>.</param>
	/// <param name="noVsys">Whether the option for no virtual system is named.</param>
	[Theory]
	[InlineData(true, false, null, false)]
	[InlineData(false, true, null, false)]
	[InlineData(false, false, "vsys1", false)]
	[InlineData(false, false, null, true)]
	public async Task CommitAsync_WithAPartialOptionButNoPartial_ThrowsArgumentExceptionWithoutWriting(bool deviceAndNetwork, bool policyAndObjects, string? vsys, bool noVsys)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		PaloAltoPanosCommitOptions options = new() { ExcludeDeviceAndNetwork = deviceAndNetwork, ExcludePolicyAndObjects = policyAndObjects, Vsys = vsys, NoVsys = noVsys };
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region Virtual system names and comments

	/// <summary>
	/// Verifies that a virtual system name of ASCII letters, digits, dots, underscores and hyphens, of any length, is written as given, also when it reads like a word of the line.
	/// </summary>
	/// <param name="vsys">The virtual system name.</param>
	[Theory]
	[MemberData(nameof(AcceptedVsysNames))]
	public async Task CommitAsync_WithAnAcceptedVsysName_WritesItAsGiven(string vsys)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Partial = true, Vsys = vsys }, Ct);

		// Assert
		Assert.Contains($"commit partial vsys {vsys}\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a virtual system name with a blank, a separator, a quote, a line break or a non-ASCII letter is refused before anything is written.
	/// </summary>
	/// <param name="vsys">The virtual system name.</param>
	[Theory]
	[MemberData(nameof(RefusedVsysNames))]
	public async Task CommitAsync_WithARefusedVsysName_ThrowsArgumentExceptionWithoutWriting(string vsys)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Partial = true, Vsys = vsys }, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that these comments are written as given inside the quotes: white space only, an apostrophe, non-ASCII text, a percent sign, a dollar sign, braces and a comment of 1,000
	/// characters (the length is not capped).
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(AcceptedComments))]
	public async Task CommitAsync_WithAnAcceptedComment_WritesItQuoted(string comment)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Comment = comment }, Ct);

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
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Comment = string.Empty }, Ct);

		// Assert
		Assert.Contains("commit\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a comment with a control character, a quote or a backslash is refused as an invalid argument before anything is written, without echoing the comment.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(RefusedComments))]
	public async Task CommitAsync_WithARefusedComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		PaloAltoPanosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new PaloAltoPanosCommitOptions { Comment = comment }, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.DoesNotContain(comment, exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region Verdict of the job

	/// <summary>
	/// Verifies which results of the job count as success: the marker in any letter case, with more text after it, or inside a longer line counts; a different spelling, a double blank, a
	/// partial phrase, a failure text and an empty result do not. A job that does not succeed is a rejected configuration that carries the job text in its output.
	/// </summary>
	/// <param name="result">The lines the device prints after the progress.</param>
	/// <param name="succeeds">Whether the commit counts as a success.</param>
	[Theory]
	[MemberData(nameof(JobResults))]
	public async Task CommitAsync_WithAJobResult_CountsOnlyTheMarkerOfSuccess(string result, bool succeeds)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "..........55%", ".100%", result]);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(result, await commit, StringComparison.Ordinal);
		}
		else
		{
			DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
			Assert.Equal("commit", exception.Command);
			Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
			Assert.False(exception.IsRetriable);
			Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
			Assert.Contains("100%", exception.Output, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a job that succeeds without printing any progress is accepted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheJobSucceedsWithoutProgressLines_Succeeds()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [SUCCESS]);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(SUCCESS, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a job that fails before the progress reaches the end is a rejected configuration at once, with the job text in the output.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheJobFailsBeforeFullProgress_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "..........55%", "Commit failed", "Validation Error:"]);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.Contains("55%", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the echo of the commit line is not part of the verdict: a description that equals the marker, with a job that fails, is a failed commit.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDescriptionEqualsTheMarkerAndTheJobFails_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(SUCCESS, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that any occurrence of the marker after the echo counts: a progress line that contains it, followed by a job that fails, is judged a success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenAProgressLineContainsTheMarkerAndTheJobFails_Succeeds()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "note: " + SUCCESS + " is expected", ".100%", "Commit failed"]);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Commit failed", output, StringComparison.Ordinal);
	}

	#endregion

	#region Waiting for the job

	/// <summary>
	/// Verifies that the job is waited for as long as the default of 120 seconds from the commit line: a job whose progress reaches the end at 118, 119 or 120 seconds succeeds, and one
	/// that reaches it a second later is an unknown outcome.
	/// </summary>
	/// <param name="jobSeconds">The duration of the job before the last progress second.</param>
	/// <param name="succeeds">Whether the commit succeeds.</param>
	[Theory]
	[InlineData(117, true)]
	[InlineData(119, true)]
	[InlineData(120, false)]
	public async Task CommitAsync_WithAJobOfSeveralSeconds_WaitsAtMostTheDefault(int jobSeconds, bool succeeds)
	{
		// Arrange
		PanosScript device = new() { CommitDuration = TimeSpan.FromSeconds(jobSeconds) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(SUCCESS, await commit, StringComparison.Ordinal);
		}
		else
		{
			DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
			Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
			Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, exception.FailureKind);
			Assert.False(exception.IsRetriable);
			Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		}
	}

	/// <summary>
	/// Verifies that the wait is one bound from the commit line, not a quiet timer: with a job of 30 seconds, a result 80 seconds after the end of the progress is a success, and one 90
	/// seconds after it is an unknown outcome.
	/// </summary>
	/// <param name="messageDelaySeconds">The time between the end of the progress and the result.</param>
	/// <param name="succeeds">Whether the commit succeeds.</param>
	[Theory]
	[InlineData(80, true)]
	[InlineData(90, false)]
	public async Task CommitAsync_WhenTheResultFollowsTheProgressLate_WaitsAtMostTheDefaultFromTheCommitLine(int messageDelaySeconds, bool succeeds)
	{
		// Arrange
		PanosScript device = new() { CommitDuration = TimeSpan.FromSeconds(30), MessageDelay = TimeSpan.FromSeconds(messageDelaySeconds) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(SUCCESS, await commit, StringComparison.Ordinal);
		}
		else
		{
			await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		}
	}

	/// <summary>
	/// Verifies that a commit through the session waits for a job of 60 seconds, longer than the read timeout of configuration lines (15 seconds in these options).
	/// </summary>
	[Fact]
	public async Task CommitAsync_ThroughTheSession_WaitsForAJobLongerThanTheConfigurationReadTimeout()
	{
		// Arrange
		PanosScript device = new() { CommitDuration = TimeSpan.FromSeconds(60) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(SUCCESS, output, StringComparison.Ordinal);
	}

	#endregion

	#region Configuration mode around the commit

	/// <summary>
	/// Verifies that a commit that starts in configuration mode enters nothing, writes the commit line, and still leaves configuration mode afterwards.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheSessionIsAlreadyInConfigurationMode_EntersNothingAndLeavesTheMode()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		int writesBefore = transport.Writes.Count;

		// Act
		await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["commit\n", "exit\n"], transport.Writes.Skip(writesBefore).Where(static write => write != "\n"));
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit that succeeded but could not leave configuration mode is an unknown outcome that wraps the mode failure, because the caller cannot tell what state the
	/// device is in.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheExitAfterTheJobIsRefused_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		transport.On("exit\n", "exit\r\nthe configuration is locked\r\n" + CONFIG_PROMPT);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.IsType<DeviceModeException>(exception.InnerException);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	/// <summary>
	/// Verifies that a send that asks to save is refused before anything is written, whether or not it also commits: the platform has no save command, because the commit is what persists, so the save could only fail after the lines.
	/// </summary>
	/// <param name="commit">Whether the send also commits.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfter_WritesNothing(bool commit)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set deviceconfig system hostname edge01"], new ConfigOptions { SaveAfter = true, CommitAfter = commit }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.EndsWith("Remove SaveAfter and commit the change (CommitAfter).", refusal.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	/// <summary>Makes the device echo the commit line and print the given lines at once, followed by the configuration prompt.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="line">The commit line without its line end.</param>
	/// <param name="lines">The lines of the job; an empty line is left out.</param>
	private static void JobReply(ScriptedDeviceTransport transport, string line, string[] lines) =>
		transport.On(line + "\n", line + "\r\n" + string.Concat(lines.Where(static text => text.Length > 0).Select(static text => text + "\r\n")) + CONFIG_PROMPT);
}
