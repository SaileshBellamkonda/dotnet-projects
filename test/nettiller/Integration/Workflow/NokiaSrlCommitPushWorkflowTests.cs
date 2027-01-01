// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// O6 on Nokia SR Linux, a commit-model platform with a private candidate: one push with a commit and one refused for lacking it, in a class of their own
/// like <see cref="VyosCommitPushWorkflowTests"/>. The read-back branches are covered on Junos and IOS XR in <see cref="CommitPushWorkflowTests"/>. The device is
/// the <c>NokiaSrlScript</c> simulator, whose texts come from a real SR Linux 26.7.2 (see <c>NokiaSrlCaptures</c>).
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NokiaSrlCommitPushWorkflowTests(WorkflowFixture fixture) : IClassFixture<WorkflowFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string TOKEN = "nt-it-srl";

	private WorkflowIntegrationHost Host => fixture.Host;

	private static ConfigChangeV2 Change(bool commit) => new(SimulatedDevices.ChangeLines("nokia_srl", TOKEN))
	{
		CommitAfter = commit,
		Verify = new ConfigVerifyV2([SimulatedDevices.ConfigCommand("nokia_srl")], [TOKEN]) { Timeout = TimeSpan.FromSeconds(3), Interval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(1) },
		BackupBeforeChange = false,
		CaptureAfterChange = false,
		SaveMode = ConfigPushSaveMode.SaveIfSupported,
		ErrorPattern = "Parsing error",
	};

	/// <summary>
	/// Verifies a committed push on SR Linux: the commit ran once, the verification found the line in the active configuration (<c>info from running /</c>), and the save
	/// (<c>save startup</c>) was sent as its own step.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnNokiaSrlWithCommitAfter_CommitsVerifiesAndSaves()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("nokia_srl", store), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "nokia_srl"), Change(commit: true)) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.True(result.Outcome == ConfigPushOutcome.Applied, $"{result.Outcome} {result.ErrorCode} {result.Error}");
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.Single(store.Commits);
		Assert.Contains(store.Lines, static line => line.Contains(TOKEN, StringComparison.Ordinal));
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
	}

	/// <summary>
	/// Verifies the commit-safety guard on SR Linux, where an uncommitted change is discarded when the session ends: without <c>CommitAfter</c> the push is refused as
	/// <c>ConfigRejected</c> and no connection to the device is ever opened.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnNokiaSrlWithoutCommitAfter_IsRefusedBeforeAnySessionIsOpened()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("nokia_srl", store), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "nokia_srl"), Change(commit: false)) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.Equal(0, device.AcceptedSessions);
		Assert.Empty(store.Lines);
	}
}
