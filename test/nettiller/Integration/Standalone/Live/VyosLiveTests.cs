// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>vyos</c> driver against a real VyOS node (the stream image, deployed by containerlab), through the public client and session API only: the rows every router class runs, plus a multi-line
/// change committed and read back, the private candidate discarded when the session leaves configuration mode, the commit model (a commit with a comment, a trial commit refused), and detection.
/// </summary>
/// <remarks>
/// Facts of the node that shape the rows: a rejected <c>set</c> prints <c>Configuration path: [x] is not valid</c> and the candidate is private to the CLI session, so a rejected send leaves nothing
/// behind; a configuration session that ends without a commit is left with <c>exit discard</c>; the platform declares no trial commit, so a commit with a delay is refused before anything is written
/// (a trial commit on a real VyOS can reboot it when the confirmation never comes).
/// </remarks>
/// <param name="lab">The VyOS lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "VyOS")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosLiveTests(VyosRouterLab lab) : RouterLiveTests<VyosRouterLab>(lab)
{
	private const string LOOPBACK_DESCRIPTION = "interfaces loopback lo description";

	private static readonly ConfigOptions _commit = new() { CommitAfter = true };

	/// <inheritdoc/>
	private protected override string ShowPattern => @"(?m)^Version:\s+VyOS\s";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => $"admin@{RouterLab.NODE}:~$";

	/// <inheritdoc/>
	private protected override string LongCommand => "ping 127.0.0.1";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new([$"set {LOOPBACK_DESCRIPTION} nt-live-reject", "set bogus path", "set never sent"], 1, "Configuration path: [bogus] is not valid", _commit, Restore: null);

	/// <summary>
	/// Verifies a multi-line change on the real node: three <c>set</c> lines are staged and committed in one send, and the running configuration (<c>show configuration commands</c>) holds each of them.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_MultiLineSetWithCommit_AppliesAndReadsBack()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		string[] lines =
		[
			$"set {LOOPBACK_DESCRIPTION} nt-live-multi",
			"set system static-host-mapping host-name nt-live-host inet 192.0.2.7",
			"set system static-host-mapping host-name nt-live-host alias nt-live-alias",
		];

		// Act
		ConfigResult result;
		string running;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, lines, _commit, limit.Token);
			running = (await live.Client.SendCommandAsync(router.Target, "show configuration commands", null, limit.Token)).Output;
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"delete {LOOPBACK_DESCRIPTION}", "delete system static-host-mapping host-name nt-live-host"], _commit));
		}

		// Assert
		Assert.True(result.Committed);
		Assert.False(result.ErrorDetected);
		Assert.Contains($"set {LOOPBACK_DESCRIPTION} 'nt-live-multi'", running, StringComparison.Ordinal);
		Assert.Contains("set system static-host-mapping host-name nt-live-host inet '192.0.2.7'", running, StringComparison.Ordinal);
		Assert.Contains("set system static-host-mapping host-name nt-live-host alias 'nt-live-alias'", running, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies discard on the real node: a line staged without a commit is in the session's candidate (the device's own <c>compare</c> shows it), and when the session leaves configuration mode the
	/// candidate is discarded, so the running configuration never holds it and the session is back at the operational prompt.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_LinesWithoutACommit_AreDiscardedWhenTheSessionLeavesConfigurationMode()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		ConfigResult staged;
		string compare;
		CommandResult running;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			staged = await session.SendConfigAsync([$"set {LOOPBACK_DESCRIPTION} nt-live-discard"], new ConfigOptions(), limit.Token);
			compare = (await session.SendCommandAsync("compare", null, limit.Token)).Output;
			_ = await session.ExitConfigModeAsync(limit.Token);
			running = await session.SendCommandAsync("show configuration commands", null, limit.Token);
		}

		// Assert
		Assert.False(staged.Committed);
		Assert.Contains("nt-live-discard", compare, StringComparison.Ordinal);
		Assert.DoesNotContain("nt-live-discard", running.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, running.Prompt);
	}

	/// <summary>Verifies the commit model of the real node: a commit with a comment applies the change and the device records the comment in its commit history (<c>show system commit</c>).</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Commit_WithAComment_IsRecordedInTheCommitHistory()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		ConfigOptions options = _commit with { CommitComment = "nt live comment" };

		// Act
		ConfigResult result;
		string history;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, [$"set {LOOPBACK_DESCRIPTION} nt-live-comment"], options, limit.Token);
			history = (await live.Client.SendCommandAsync(router.Target, "show system commit", null, limit.Token)).Output;
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"delete {LOOPBACK_DESCRIPTION}"], _commit));
		}

		// Assert
		Assert.True(result.Committed);
		Assert.Contains("nt live comment", history, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other half of the commit model: the platform declares no trial commit, so a commit with a confirmation delay is refused with <see cref="DeviceUnsupportedException"/> before
	/// anything is written, and the session goes on answering at the operational prompt.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Commit_TrialCommit_IsRefusedBeforeAnythingIsSent()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		Exception? refusal;
		bool shellStateKnown;
		CommandResult after;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			refusal = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(5) }, limit.Token));
			shellStateKnown = session.IsShellStateKnown;
			after = await session.SendCommandAsync(router.Node.ShowCommand, null, limit.Token);
		}

		// Assert
		Assert.IsType<DeviceUnsupportedException>(refusal);
		Assert.True(shellStateKnown);
		Assert.Matches(ShowPattern, after.Output);
		Assert.Equal(OperationalPrompt, after.Prompt);
	}

	/// <summary>
	/// Records the fixture of the VyOS platform when the record switch is on: the scenario of the platform runs on this node through the recording decorator, and the scrubbed transcript and the results of the run are written to the directory that
	/// <c>NETTILLER_IT_RECORD</c> names, after the replay of the transcript has given the same results. Without the switch the test skips and writes nothing.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Record_TheScrubbedFixture_WhenTheRecordSwitchIsOn()
	{
		// Arrange
		string directory = FixtureRecorder.RequireSwitch();
		RouterNode router = await Lab.RequireAsync();
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string transcript = await FixtureRecorder.RecordAsync(RecordedPlatforms.Vyos, router, directory, limit.Token);

		// Assert
		Assert.True(File.Exists(transcript));
	}

	/// <summary>
	/// Verifies detection on the real node, with no device type in the target or the options: the <c>vyos</c> signatures find it at accuracy 90 and nothing else scores.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectVyos_OnARealNodeWithoutAHint_FindsVyosAndNothingElse()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node, withDeviceType: false);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		DeviceTypeDetectionResult result = await live.Client.DetectDeviceTypeAsync(router.UntypedTarget, null, limit.Token);
		Note($"Detection took {stopwatch.Elapsed.TotalSeconds:F1} s: {string.Join(", ", result.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"))}");

		// Assert
		Assert.Equal("vyos", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
		Assert.Equal(["vyos"], result.Candidates.Select(static candidate => candidate.DeviceType));
	}
}
