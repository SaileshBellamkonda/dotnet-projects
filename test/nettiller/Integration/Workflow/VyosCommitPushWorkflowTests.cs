// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Config/Push</c> on VyOS, the commit-model platform whose sessions are slower than most (its driver settles the channel after the prompt): one push with a commit and one refused for
/// lacking it, in a class of their own so that they run beside the other classes instead of stretching one of them. The read-back branches are covered on Junos and IOS XR in
/// <see cref="CommitPushWorkflowTests"/>.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class VyosCommitPushWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string TOKEN = "nt-it-vyos";

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ConfigChangeV2 Change(bool commit) => new(SimulatedDevices.ChangeLines("vyos", TOKEN))
	{
		CommitAfter = commit,
		Verify = new ConfigVerifyV2([SimulatedDevices.ConfigCommand("vyos")], [TOKEN]) { Timeout = TimeSpan.FromSeconds(3), Interval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(1) },
		BackupBeforeChange = false,
		CaptureAfterChange = false,
		SaveMode = ConfigPushSaveMode.SaveIfSupported,
		ErrorPattern = "Set failed",
	};

	/// <summary>
	/// Verifies a committed push on VyOS: the commit ran once, the verification found the line in the active configuration, and the save (VyOS has one, unlike Junos and XR)
	/// was sent as its own step.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnVyosWithCommitAfter_CommitsVerifiesAndSaves()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("vyos", store), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "vyos"), Change(commit: true)) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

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
	/// Verifies the commit-safety guard on VyOS, where an uncommitted change is discarded when the session ends: without <c>CommitAfter</c> the push is refused as
	/// <c>ConfigRejected</c> and no connection to the device is ever opened.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnVyosWithoutCommitAfter_IsRefusedBeforeAnySessionIsOpened()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("vyos", store), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "vyos"), Change(commit: false)) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.Equal(0, device.AcceptedSessions);
		Assert.Empty(store.Lines);
	}
}
