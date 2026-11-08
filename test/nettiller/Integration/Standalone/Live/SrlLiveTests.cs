// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>nokia_srl</c> driver against a real Nokia SR Linux node (deployed by containerlab), through the public client and session API only: the rows every router class runs, plus a multi-line change
/// committed and read back by the node itself, the candidate discarded when the session leaves configuration mode, the commit model (<c>commit stay</c>; a trial commit refused), and detection.
/// </summary>
/// <remarks>
/// The driver stages in a named candidate of its own for each session, so the discard row reads the list of the candidates the router holds with the node's own <c>sr_cli</c>. A rejected line prints
/// <c>Parsing error: Unknown token ...</c>; the driver then discards the candidate.
/// </remarks>
/// <param name="lab">The SR Linux lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "SrLinux")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SrlLiveTests(SrlRouterLab lab) : RouterLiveTests<SrlRouterLab>(lab)
{
	private const string SYSTEM_INFORMATION = "info from running / system information";

	private const string ABANDON_SCRIPT = "/tmp/nt-live-abandoned.cli";

	private static readonly ConfigOptions _commit = new() { CommitAfter = true };

	/// <inheritdoc/>
	private protected override string ShowPattern => @"Software Version\s*:\s*v\d+\.\d+\.\d+";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => $"A:admin@{RouterLab.NODE}#";

	/// <inheritdoc/>
	private protected override string LongCommand => "ping 127.0.0.1 network-instance mgmt";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new(["set / system information location nt-live-reject", "set / bogus-path foo", "set / system information contact never-sent"], 1, "Parsing error: Unknown token", _commit, Restore: null);

	/// <summary>
	/// Verifies a multi-line change on the real node: two <c>set</c> lines are staged and committed (<c>commit stay</c>) in one send, and both the session and the node's own <c>sr_cli</c> read them back
	/// from the running configuration.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_MultiLineSetWithCommit_AppliesAndReadsBack()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		string[] lines = ["set / system information location nt-live-multi", "set / system information contact nt-live-contact"];

		// Act
		ConfigResult result;
		string throughTheSession;
		string onTheNode;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, lines, _commit, limit.Token);
			throughTheSession = (await live.Client.SendCommandAsync(router.Target, SYSTEM_INFORMATION, null, limit.Token)).Output;
			onTheNode = await router.ExecAsync($"sr_cli \"{SYSTEM_INFORMATION}\"", limit.Token);
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend(["delete / system information location", "delete / system information contact"], _commit));
		}

		// Assert
		Assert.True(result.Committed);
		Assert.All(
			[throughTheSession, onTheNode],
			text =>
			{
				Assert.Matches(@"location\s+nt-live-multi\b", text);
				Assert.Matches(@"contact\s+nt-live-contact\b", text);
			});
	}

	/// <summary>
	/// Verifies discard on the real node: a line staged without a commit, in a session that then leaves configuration mode, is discarded by the driver: the candidate of <c>admin</c>, read by the node's
	/// own <c>sr_cli</c> afterwards, holds no candidate of the driver, the running configuration does not hold the line, and the session is back at the operational prompt.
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
		CommandResult after;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			staged = await session.SendConfigAsync(["set / system information contact nt-live-discard"], new ConfigOptions(), limit.Token);
			_ = await session.ExitConfigModeAsync(limit.Token);
			after = await session.SendCommandAsync(SYSTEM_INFORMATION, null, limit.Token);
		}

		string candidates = await CandidatesAsync(router, limit.Token);
		string running = await router.ExecAsync($"sr_cli \"{SYSTEM_INFORMATION}\"", limit.Token);

		// Assert
		Assert.False(staged.Committed);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
		Assert.DoesNotContain("nt-live-discard", running, StringComparison.Ordinal);
		Assert.DoesNotContain("nt-live-discard", after.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, after.Prompt);
	}

	/// <summary>
	/// Verifies on the real node that two sessions of one account do not share a candidate: while one holds a staged line, the other commits its own line only, and the first commits its line afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_OfTwoSessionsOfOneAccount_EachCommitsOnlyItsOwnLines()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string betweenTheCommits;
		string afterBoth;
		string candidates;
		try
		{
			await using (DeviceSession first = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token))
			await using (DeviceSession second = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token))
			{
				_ = await first.SendConfigAsync(["set / system information location nt-live-first"], new ConfigOptions { ExitConfigMode = false }, limit.Token);
				_ = await second.SendConfigAsync(["set / system information contact nt-live-second"], _commit, limit.Token);
				betweenTheCommits = await router.ExecAsync($"sr_cli \"{SYSTEM_INFORMATION}\"", limit.Token);
				_ = await first.CommitAsync(new CommitRequest(), limit.Token);
			}

			afterBoth = await router.ExecAsync($"sr_cli \"{SYSTEM_INFORMATION}\"", limit.Token);
			candidates = await CandidatesAsync(router, limit.Token);
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend(["delete / system information location", "delete / system information contact"], _commit));
		}

		// Assert
		Assert.Matches(@"contact\s+nt-live-second\b", betweenTheCommits);
		Assert.DoesNotContain("nt-live-first", betweenTheCommits, StringComparison.Ordinal);
		Assert.Matches(@"location\s+nt-live-first\b", afterBoth);
		Assert.Matches(@"contact\s+nt-live-second\b", afterBoth);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies on the real node that a send succeeds when lost sessions filled it with candidates: the node refuses one more than it keeps, and the driver reads which candidates no session is on,
	/// clears them, and enters its own.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_WhenAbandonedCandidatesFillTheNode_ClearsThemAndSends()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		_ = await router.ExecAsync(
			$"sh -c \"for n in 0 1 2 3 4 5 6 7 8 9; do echo enter candidate private name nettiller-00000000000$n > {ABANDON_SCRIPT}; echo 'set / system information contact nt-live-abandoned' >> {ABANDON_SCRIPT}; chmod 644 {ABANDON_SCRIPT}; su admin -s /bin/bash -c 'sr_cli < {ABANDON_SCRIPT}'; done\"",
			limit.Token);
		string before = await CandidatesAsync(router, limit.Token);

		// Act
		ConfigResult result;
		string after;
		string running;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, ["set / system information location nt-live-full"], _commit, limit.Token);
			after = await CandidatesAsync(router, limit.Token);
			running = await router.ExecAsync($"sr_cli \"{SYSTEM_INFORMATION}\"", limit.Token);
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend(["delete / system information location"], _commit));
		}

		// Assert
		Assert.Equal(10, Regex.Count(before, @"candidate nettiller-"));
		Assert.True(result.Committed);
		Assert.Matches(@"location\s+nt-live-full\b", running);
		Assert.DoesNotContain("nt-live-abandoned", running, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", after, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the commit model of the real node: the platform declares no trial commit, so a commit with a confirmation delay is refused with <see cref="DeviceUnsupportedException"/> before anything is
	/// written, and the session goes on answering at the operational prompt.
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
	/// Records the fixture of the Nokia SR Linux platform when the record switch is on: the scenario of the platform runs on this node through the recording decorator, and the scrubbed transcript and the results of the run are written to the directory that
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
		string transcript = await FixtureRecorder.RecordAsync(RecordedPlatforms.NokiaSrl, router, directory, limit.Token);

		// Assert
		Assert.True(File.Exists(transcript));
	}

	/// <summary>
	/// Verifies detection on the real node, with no device type in the target or the options: the <c>nokia_srl</c> signatures find it at accuracy 90 and nothing else scores (no false <c>linux</c>).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectSrl_OnARealNodeWithoutAHint_FindsNokiaSrlAndNothingElse()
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
		Assert.Equal("nokia_srl", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
		Assert.Equal(["nokia_srl"], result.Candidates.Select(static candidate => candidate.DeviceType));
	}

	/// <summary>Lists the configuration candidates the node holds, read with the node's own <c>sr_cli</c>.</summary>
	/// <param name="router">The node.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>What the node printed.</returns>
	private static Task<string> CandidatesAsync(RouterNode router, CancellationToken cancellationToken) =>
		router.ExecAsync("sr_cli \"info from state / system configuration candidate *\"", cancellationToken);
}
