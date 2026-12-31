// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// O6 on VyOS, the commit-model platform whose sessions are slower than most (its driver settles the channel after the prompt): one push with a commit and one refused for lacking it,
/// in a class of their own so that they run beside the other classes instead of stretching one of them. The read-back branches are covered on Junos and IOS XR in
/// <see cref="CommitPushOrchestrationTests"/>.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosCommitPushOrchestrationTests(DtfxFixture fixture) : IClassFixture<DtfxFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string TOKEN = "nt-it-vyos";

	private DtfxHost Host => fixture.Host;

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
	/// was sent as its own activity.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnVyosWithCommitAfter_CommitsVerifiesAndSaves()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("vyos", store), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DtfxRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(DtfxOperations.Target(device, "vyos"), Change(commit: true)) { Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.True(result.Outcome == ConfigPushOutcome.Applied, $"{result.Outcome} {result.ErrorCode} {result.Error}");
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.Single(store.Commits);
		Assert.Contains(store.Lines, static line => line.Contains(TOKEN, StringComparison.Ordinal));
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.SEND_CONFIG));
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
		DtfxRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(DtfxOperations.Target(device, "vyos"), Change(commit: false)) { Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.Equal(0, device.AcceptedSessions);
		Assert.Empty(store.Lines);
	}
}
