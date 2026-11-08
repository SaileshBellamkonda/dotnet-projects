// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>frr</c> driver against a real FRRouting node (the containerlab image, <c>vtysh</c> as the login shell), through the public client and session API only: the rows every router class runs,
/// plus a multi-line change read back by the node itself, the platform's commit model (a line takes effect as it is typed; there is no candidate to discard and no commit), and detection.
/// </summary>
/// <remarks>
/// The node's own view is read with <c>vtysh -c</c> through <c>containerlab exec</c>, which does not go through the driver under test. A rejected line prints <c>% Unknown command: ...</c>, and the lines
/// before it stay applied, so the rejected row undoes them.
/// </remarks>
/// <param name="lab">The FRR lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Frr")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrLiveTests(FrrRouterLab lab) : RouterLiveTests<FrrRouterLab>(lab)
{
	private const string SESSION_PREPARED = "SessionPrepared";

	private static readonly ConfigOptions _send = new();

	private static readonly RestoreSend _clearDescription = new(["interface lo", "no description"], _send);

	/// <inheritdoc/>
	private protected override string ShowPattern => @"(?m)^FRRouting \d+\.\d+\.\d+";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => $"{RouterLab.NODE}#";

	/// <inheritdoc/>
	private protected override string LongCommand => "ping 127.0.0.1";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new(["interface lo", "description nt-live-reject", "bogus-thing", "description never-sent"], 2, "% Unknown command: bogus-thing", _send, _clearDescription);

	/// <summary>
	/// Verifies a multi-line change on the real node: an interface block and a prefix list are sent in one call, and both the session (<c>show running-config</c>) and the node's own <c>vtysh</c> show them.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_MultiLineSet_AppliesAndReadsBack()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		string[] lines = ["interface lo", "description nt-live-multi", "exit", "ip prefix-list NT-LIVE seq 5 permit 192.0.2.0/24"];

		// Act
		ConfigResult result;
		string throughTheSession;
		string onTheNode;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, lines, _send, limit.Token);
			throughTheSession = (await live.Client.SendCommandAsync(router.Target, "show running-config", null, limit.Token)).Output;
			onTheNode = await router.ExecAsync("vtysh -c \"show running-config\"", limit.Token);
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend(["interface lo", "no description", "exit", "no ip prefix-list NT-LIVE"], _send));
		}

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.All(
			[throughTheSession, onTheNode],
			text =>
			{
				Assert.Matches(@"(?m)^interface lo\r?\n description nt-live-multi\r?$", text);
				Assert.Matches(@"(?m)^ip prefix-list NT-LIVE seq 5 permit 192\.0\.2\.0/24\r?$", text);
			});
	}

	/// <summary>
	/// Verifies the commit model of the real node: a line sent without a commit is in the running configuration at once, as the node itself reports it, because FRR applies every line as it is typed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_LineWithoutACommit_TakesEffectAtOnce()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		ConfigResult result;
		string onTheNode;
		try
		{
			result = await live.Client.SendConfigAsync(router.Target, ["interface lo", "description nt-live-immediate"], _send, limit.Token);
			onTheNode = await router.ExecAsync("vtysh -c \"show running-config\"", limit.Token);
		}
		finally
		{
			await RestoreAsync(router, _clearDescription);
		}

		// Assert
		Assert.False(result.Committed);
		Assert.Contains(" description nt-live-immediate", onTheNode, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies discard on a platform without a candidate: a send that asks for the candidate to be discarded after a rejected line is refused with <see cref="DeviceUnsupportedException"/> before a
	/// session is opened (the client prepares no session for it, where a command just before it prepared one), and the node holds none of its lines.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_DiscardOnError_IsRefusedBeforeConnectingBecauseThereIsNoCandidate()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		_ = await live.Client.SendCommandAsync(router.Target, router.Node.ShowCommand, null, limit.Token);
		int preparedBefore = live.Logs.Entries.Count(static entry => entry.Contains(SESSION_PREPARED, StringComparison.Ordinal));

		// Act
		Exception? refusal = await Record.ExceptionAsync(() => live.Client.SendConfigAsync(router.Target, ["interface lo", "description nt-live-discard"], new ConfigOptions { DiscardCandidateOnError = true }, limit.Token));
		int preparedAfter = live.Logs.Entries.Count(static entry => entry.Contains(SESSION_PREPARED, StringComparison.Ordinal));
		string onTheNode = await router.ExecAsync("vtysh -c \"show running-config\"", limit.Token);

		// Assert
		Assert.IsType<DeviceUnsupportedException>(refusal);
		Assert.Equal(1, preparedBefore);
		Assert.Equal(preparedBefore, preparedAfter);
		Assert.DoesNotContain("nt-live-discard", onTheNode, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other half of the commit model: the platform has none, so a commit is refused with <see cref="DeviceUnsupportedException"/> before anything is written, and the session goes on answering.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Commit_OnAPlatformWithoutACommitModel_IsRefusedBeforeAnythingIsSent()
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
			refusal = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: limit.Token));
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
	/// Records the fixture of the FRRouting platform when the record switch is on: the scenario of the platform runs on this node through the recording decorator, and the scrubbed transcript and the results of the run are written to the directory that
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
		string transcript = await FixtureRecorder.RecordAsync(RecordedPlatforms.Frr, router, directory, limit.Token);

		// Assert
		Assert.True(File.Exists(transcript));
	}

	/// <summary>
	/// Verifies detection on the real node, with no device type in the target or the options: the <c>frr</c> signatures find it at accuracy 90 and nothing else scores.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectFrr_OnARealNodeWithoutAHint_FindsFrrAndNothingElse()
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
		Assert.Equal("frr", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
		Assert.Equal(["frr"], result.Candidates.Select(static candidate => candidate.DeviceType));
	}
}
