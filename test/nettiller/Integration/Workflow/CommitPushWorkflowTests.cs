// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Config/Push</c> on the platforms with a commit model (Junos, IOS XR and Nokia SR Linux here, the last also in <see cref="NokiaSrlCommitPushWorkflowTests"/>; VyOS, whose driver is slow, in <see cref="VyosCommitPushWorkflowTests"/>): a change is
/// only a candidate until a commit activates it, and a commit whose outcome the client cannot tell is reconciled by reading the device back on durable timers. The scripted
/// devices are the transcript simulators of <c>NetTiller.Core.Tests</c>; what a commit activated lives in a store that the next connection reads.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class CommitPushWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static string ErrorPattern(string deviceType) => deviceType switch
	{
		"juniper_junos" => "syntax error",
		"cisco_xr" => "Invalid input",
		"nokia_srl" => "Parsing error",
		"vyos" => "Set failed",
		_ => "Invalid command",
	};

	private static ConfigChangeV2 Change(string deviceType, string token, bool commit = true, bool verify = true) => new(SimulatedDevices.ChangeLines(deviceType, token))
	{
		CommitAfter = commit,
		CommitTimeout = TimeSpan.FromSeconds(2),
		CommitReconcileTimeout = TimeSpan.FromSeconds(4),
		Verify = verify
			? new ConfigVerifyV2([SimulatedDevices.ConfigCommand(deviceType)], [Regex.Escape(token)])
			{
				Timeout = TimeSpan.FromSeconds(3),
				Interval = TimeSpan.FromSeconds(1),
				BackoffCoefficient = 1.0,
				MaxInterval = TimeSpan.FromSeconds(1),
			}
			: null,
		SaveMode = ConfigPushSaveMode.None,
		ErrorPattern = ErrorPattern(deviceType),
	};

	private static string Token() => "nt-it-" + Guid.NewGuid().ToString("N")[..8];

	/// <summary>Starts a device of a platform and returns its store together with the server.</summary>
	private static async Task<(ConfigStore Store, ScriptedSshServer Server)> StartAsync(string deviceType, CancellationToken cancellationToken = default)
	{
		ConfigStore store = new();
		return (store, await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel(deviceType, store), cancellationToken: cancellationToken));
	}

	/// <summary>Runs one push per commit-model platform at the same time, each against its own device.</summary>
	private async Task<IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)>> PushOnEveryPlatformAsync(
		CommitFault fault,
		CancellationToken testToken,
		bool commit = true,
		bool verify = true)
	{
		List<(string DeviceType, ConfigStore Store, ScriptedSshServer Server)> devices = [];
		foreach (string deviceType in SimulatedDevices.FastCommitModelTypes)
		{
			(ConfigStore store, ScriptedSshServer server) = await StartAsync(deviceType, testToken);
			store.Fault = fault;
			devices.Add((deviceType, store, server));
		}

		WorkflowRun<ConfigPushResultV2>[] runs = await Task.WhenAll(devices.Select(device => Host.RunPushAsync(
			new ConfigPushInputV2(WorkflowOperations.Target(device.Server, device.DeviceType, device.DeviceType), Change(device.DeviceType, Token(), commit, verify)) { Retry = WorkflowOperations.Retry(1) },
			testToken)));
		return [.. devices.Select((device, index) => (device.DeviceType, device.Store, device.Server, runs[index]))];
	}

	private static async Task DisposeAllAsync(IEnumerable<ScriptedSshServer> servers, CancellationToken cancellationToken = default)
	{
		foreach (ScriptedSshServer server in servers)
		{
			await server.DisposeAsync().AsTask().WaitAsync(cancellationToken);
		}
	}

	#region Commit

	/// <summary>
	/// Verifies that a push with <c>CommitAfter</c> activates the change on the commit-model platforms: the commit ran once on the device, the lines are in its active
	/// configuration, the verification found them, and the result says the change was committed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WithCommitAfter_ActivatesTheChangeOnTheCommitModelPlatforms()
	{
		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)> results = await PushOnEveryPlatformAsync(CommitFault.None, testToken);
		try
		{
			// Assert
			foreach ((string deviceType, ConfigStore store, _, WorkflowRun<ConfigPushResultV2> run) in results)
			{
				ConfigPushResultV2 result = run.Completed;
				Assert.True(result.Outcome == ConfigPushOutcome.Applied, $"{deviceType}: {result.Outcome} {result.ErrorCode} {result.Error}");
				Assert.True(result.Committed, deviceType);
				Assert.False(result.CommitReconciled, deviceType);
				Assert.True(result.ChangeApplied, deviceType);
				Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
				Assert.Single(store.Commits);
				Assert.Contains(store.Lines, static line => line.Contains("nt-it-", StringComparison.Ordinal));
				Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
			}
		}
		finally
		{
			await DisposeAllAsync(results.Select(static result => result.Server), CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the commit-safety guard on the wire: a change without <c>CommitAfter</c> would be discarded (or left pending in a shared candidate), so the step refuses it
	/// with <c>[NT:ConfigRejected]</c> before it sends anything. The workflow turns that into a failed outcome with the code, and no device ever sees a configuration line.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WithoutCommitAfter_IsRefusedAsConfigRejectedAndNoDeviceSeesAConfigurationLine()
	{
		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)> results = await PushOnEveryPlatformAsync(CommitFault.None, testToken, commit: false, verify: false);
		try
		{
			// Assert
			foreach ((string deviceType, ConfigStore store, ScriptedSshServer server, WorkflowRun<ConfigPushResultV2> run) in results)
			{
				ConfigPushResultV2 result = run.Completed;
				Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
				Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
				Assert.False(result.ChangeApplied, deviceType);
				Assert.Empty(store.Lines);
				Assert.Empty(store.Commits);
				Assert.All(server.Devices, device => Assert.Empty(device.Applied));
				Assert.Contains(run.History.Events.OfType<StepFailedRecord>(), static record => record.Reason!.Contains("[NT:ConfigRejected]", StringComparison.Ordinal));
			}
		}
		finally
		{
			await DisposeAllAsync(results.Select(static result => result.Server), CancellationToken.None);
		}
	}

	#endregion

	#region Commit outcome unknown

	/// <summary>
	/// Verifies the read-back when the device never received the commit (a hung session): the step times out with <c>CommitOutcomeUnknown</c>, the workflow reads the
	/// device on durable timers, finds its configuration as it was before, and ends <c>NotApplied</c> (with the unknown-commit code, because it can only say what it saw).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WhenTheCommitNeverReachesTheDevice_ReadsBackNotApplied()
	{
		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)> results = await PushOnEveryPlatformAsync(CommitFault.NeverExecuted, testToken);
		try
		{
			// Assert
			foreach ((string deviceType, ConfigStore store, _, WorkflowRun<ConfigPushResultV2> run) in results)
			{
				ConfigPushResultV2 result = run.Completed;
				Assert.True(result.Outcome == ConfigPushOutcome.NotApplied, $"{deviceType}: {result.Outcome} {result.ErrorCode} {result.Error}");
				Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
				Assert.True(result.CommitReconciled, deviceType);
				Assert.False(result.Committed, deviceType);
				Assert.False(result.ChangeApplied, deviceType);
				Assert.Empty(store.Lines);
				Assert.Contains(run.History.Events.OfType<StepFailedRecord>(), static record => record.Reason!.Contains("[NT:CommitOutcomeUnknown]", StringComparison.Ordinal));
				Assert.True(run.History.Scheduled(WorkflowOperations.GET_CONFIG) >= 2, "The backup and at least one read-back.");
				Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
			}
		}
		finally
		{
			await DisposeAllAsync(results.Select(static result => result.Server), CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the read-back when the device did commit but its answer never came: the read-back sees a configuration that differs from the one before, the verification
	/// proves it is the change, and the push ends <c>Applied</c> with <c>CommitReconciled</c> set. The step was not retried and nothing was rolled back.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WhenTheCommitRunsButIsNeverAnswered_ReadsBackAppliedAfterVerifyingTheChange()
	{
		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)> results = await PushOnEveryPlatformAsync(CommitFault.ExecutedButSilent, testToken);
		try
		{
			// Assert
			foreach ((string deviceType, ConfigStore store, _, WorkflowRun<ConfigPushResultV2> run) in results)
			{
				ConfigPushResultV2 result = run.Completed;
				Assert.True(result.Outcome == ConfigPushOutcome.Applied, $"{deviceType}: {result.Outcome} {result.ErrorCode} {result.Error}");
				Assert.True(result.CommitReconciled, deviceType);
				Assert.True(result.Committed, deviceType);
				Assert.True(result.ChangeApplied, deviceType);
				Assert.False(result.RollbackAttempted, deviceType);
				Assert.Single(store.Commits);
				Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
			}
		}
		finally
		{
			await DisposeAllAsync(results.Select(static result => result.Server), CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the honest end of the read-back: the device committed, its answer never came, and the change has no verification, so nothing can prove that the differing
	/// configuration is the change. The push ends <c>Unknown</c> with the unknown-commit code (the change is on the device; the caller must look before sending it again).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WhenTheCommitRunsButIsNeverAnsweredAndThereIsNothingToVerify_EndsUnknown()
	{
		// Act
		CancellationToken testToken = TestContext.Current.CancellationToken;
		IReadOnlyList<(string DeviceType, ConfigStore Store, ScriptedSshServer Server, WorkflowRun<ConfigPushResultV2> Run)> results = await PushOnEveryPlatformAsync(CommitFault.ExecutedButSilent, testToken, verify: false);
		try
		{
			// Assert
			foreach ((string deviceType, ConfigStore store, _, WorkflowRun<ConfigPushResultV2> run) in results)
			{
				ConfigPushResultV2 result = run.Completed;
				Assert.True(result.Outcome == ConfigPushOutcome.Unknown, $"{deviceType}: {result.Outcome} {result.ErrorCode} {result.Error}");
				Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
				Assert.False(result.ChangeApplied, "The result never claims a change it could not prove.");
				Assert.Single(store.Commits);
				Assert.Contains(store.Lines, static line => line.Contains("nt-it-", StringComparison.Ordinal));
			}
		}
		finally
		{
			await DisposeAllAsync(results.Select(static result => result.Server), CancellationToken.None);
		}
	}

	#endregion
}
