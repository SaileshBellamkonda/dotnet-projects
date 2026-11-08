// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// T2, lab rows through the product orchestrations: the polling orchestration (<c>NetTiller/Device/WaitUntilReachable</c>) and the command orchestration (<c>NetTiller/Device/Run</c>) over the real worker
/// against a real OpenSSH server of this class alone. A credential that stopped working or a host key that changed must stop the orchestration after ONE attempt (anything else keeps knocking on a
/// locked-down account or hammers a device nobody can reach); a server that is merely full must not (the orchestration keeps polling with durable timers until it is let in). The count of failed logins in the
/// log of <c>sshd</c> is the independent witness of how many times the worker really tried.
/// </summary>
/// <param name="fixture">The lab server of this class.</param>
[Trait("Category", "Docker")]
[Collection(SshLabCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LabOrchestrationTests(SshLabFixture fixture) : IClassFixture<SshLabFixture>
{
	private const int TIMEOUT_MILLISECONDS = 300_000;

	private const string PROBE_ACTIVITY = "NetTiller/Connection/Test";

	private const string FAILED_LOGIN = "Failed password for";

	private const string ROTATED = "nt-lab-rotated-password-2";

	#region Rotated password

	/// <summary>
	/// Verifies that the polling orchestration gives up at once on a credential that no longer works. The password of the account is changed on the server while the worker still holds the old one: the first probe
	/// is refused (<c>AuthFailed</c>, non-retriable), so the orchestration returns it after exactly one probe, schedules no timer, and the server counts exactly one failed login. After the password is back,
	/// the same orchestration on the same worker connects.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WithARotatedPassword_StopsAfterOneProbeAndOneFailedLogin()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO"], testToken);
			await using DtfxHost host = await StartAsync(lab, testToken);
			await lab.SetPasswordAsync(ROTATED, testToken);
			int failedBefore = await lab.CountLogAsync(FAILED_LOGIN, testToken);

			// Act
			DtfxRun<DeviceProbeResultV2> refused = await WaitAsync(host, lab, testToken);
			await lab.SyncLogAsync(testToken);
			int failed = await lab.CountLogAsync(FAILED_LOGIN, testToken) - failedBefore;
			await lab.RestoreAsync(testToken);
			DtfxRun<DeviceProbeResultV2> reachable = await WaitAsync(host, lab, testToken);

			// Assert
			Assert.False(refused.Completed.Connected);
			Assert.Equal(DeviceErrorCodes.AUTH_FAILED, refused.Completed.ErrorCode);
			Assert.Equal(1, refused.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, refused.History.Count(DtfxHistory.TIMER_CREATED));
			Assert.Equal(1, failed);
			Assert.True(reachable.Completed.Connected, reachable.Completed.Error);
			Assert.Equal(lab.Target.HostKeyFingerprintSha256, reachable.Completed.HostKeyFingerprintSha256);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies the same for the command orchestration with a retry policy of three attempts: a rotated password is <c>AuthFailed</c>, the orchestration reports it as the failed outcome of the device, the batch
	/// activity is scheduled once whatever the policy allows, and the server counts exactly one failed login (the lockout risk of a retry that did not stop).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceRun_WithARotatedPassword_IsNotRetriedAndCostsOneFailedLogin()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO"], testToken);
			await using DtfxHost host = await StartAsync(lab, testToken);
			await lab.SetPasswordAsync(ROTATED, testToken);
			int failedBefore = await lab.CountLogAsync(FAILED_LOGIN, testToken);

			// Act
			DtfxRun<DeviceRunResultV2> run = await host.RunDeviceAsync(new DeviceRunInputV2(Target(lab), new CommandRunSpecV2(["uname"])) { Retry = DtfxOperations.Retry(3) }, testToken);
			await lab.SyncLogAsync(testToken);
			int failed = await lab.CountLogAsync(FAILED_LOGIN, testToken) - failedBefore;

			// Assert
			Assert.Equal(DeviceOutcome.Failed, run.Completed.Outcome);
			Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Completed.ErrorCode);
			Assert.Equal(1, run.History.Scheduled(DtfxOperations.SEND_BATCH));
			Assert.Equal(1, run.History.Count(DtfxHistory.TASK_FAILED));
			Assert.Equal(1, failed);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Host key rotation

	/// <summary>
	/// Verifies a host key that changed under a pin: the polling orchestration stops after one probe (<c>HostKeyRejected</c>, non-retriable, no timer), the result names the key the server presented (the
	/// fingerprint <c>ssh-keygen</c> reads from the new key file), the server saw no login attempt at all (the refusal is before authentication), and a worker that pins the new key connects.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_AfterTheHostKeysChanged_StopsAfterOneProbeNamesTheNewKeyAndConnectsOnceItIsPinned()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO"], testToken);
			await using DtfxHost oldPin = await StartAsync(lab, testToken);
			await lab.RotateHostKeysAsync(cancellationToken: testToken);
			string rotated = await lab.ReadHostKeyFingerprintAsync("ed25519", testToken);
			int loginsBefore = await lab.CountLogAsync("Accepted|Failed", testToken);

			// Act
			DtfxRun<DeviceProbeResultV2> refused = await WaitAsync(oldPin, lab, testToken);
			await lab.SyncLogAsync(testToken);
			int logins = await lab.CountLogAsync("Accepted|Failed", testToken) - loginsBefore;
			await using DtfxHost newPin = await StartAsync(lab, testToken, fingerprint: rotated);
			DtfxRun<DeviceProbeResultV2> accepted = await WaitAsync(newPin, lab, testToken);

			// Assert
			Assert.False(refused.Completed.Connected);
			Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, refused.Completed.ErrorCode);
			Assert.Equal(rotated, refused.Completed.HostKeyFingerprintSha256);
			Assert.Equal(1, refused.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, refused.History.Count(DtfxHistory.TIMER_CREATED));
			Assert.Equal(0, logins);
			Assert.True(accepted.Completed.Connected, accepted.Completed.Error);
			Assert.Equal(rotated, accepted.Completed.HostKeyFingerprintSha256);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	#region Full server

	/// <summary>
	/// Verifies the contrast: a server that is full (one connection holds the login phase of <c>MaxStartups 1:100:1</c>, so every new connection is dropped) is a transient condition. The first probe fails with
	/// <c>ConnectFailed</c> (retriable), the orchestration waits on a durable timer instead of giving up, and it connects on a later probe once the held connection is gone. Every probe but the last is followed
	/// by exactly one timer.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task WaitUntilReachable_WhileTheServerDropsNewConnections_KeepsPollingWithTimersUntilItAcceptsAgain()
	{
		// Arrange
		SshLab lab = await fixture.RequireAsync();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await lab.ApplySshdConfigAsync(["LogLevel INFO", "MaxStartups 1:100:1"], testToken);
			await using DtfxHost host = await StartAsync(lab, testToken);
			int dropsBefore = await lab.CountLogAsync("drop connection #", testToken);
			await lab.HoldPreAuthConnectionAsync(testToken);

			// Act
			DeviceWaitInputV2 input = new(Target(lab)) { Timeout = TimeSpan.FromSeconds(90), Interval = TimeSpan.FromSeconds(2), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(2) };
			Task<DtfxRun<DeviceProbeResultV2>> polling = host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, testToken);
			_ = await lab.WaitForLogCountAsync("drop connection #", dropsBefore + 1, testToken);
			await lab.ReleasePreAuthConnectionsAsync(testToken);
			DtfxRun<DeviceProbeResultV2> run = await polling;

			// Assert
			Assert.True(run.Completed.Connected, run.Completed.Error);
			DtfxHistory history = run.History;
			int probes = history.Scheduled(PROBE_ACTIVITY);
			Assert.True(probes >= 2, $"{probes} probe(s): the first one must have been dropped.");
			Assert.Equal(probes - 1, history.Count(DtfxHistory.TIMER_CREATED));
			Assert.Contains(history.Events, static entry => entry.Type == DtfxHistory.TASK_COMPLETED && entry.Result is { } result && result.Contains(DeviceErrorCodes.CONNECT_FAILED, StringComparison.Ordinal));
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	#endregion

	private static Task<DtfxHost> StartAsync(SshLab lab, CancellationToken cancellationToken, string? fingerprint = null)
	{
		string pin = fingerprint ?? lab.Target.HostKeyFingerprintSha256;
		return DtfxHost.StartAsync(
			new DtfxHostOptions
			{
				Domains = [new DtfxDomain(null, lab.Target.User, lab.Target.Password, null, pin)],
				ConfigureSsh = (_, ssh) => ssh.HostKeyFingerprints[lab.Target.PinKey] = pin,
				ConfigureCore = (_, core) => core.DeviceType = lab.Target.DeviceType,
			},
			cancellationToken);
	}

	private static DeviceTargetV2 Target(SshLab lab) => new("lab-linux", lab.Target.Host, lab.Target.Port, lab.Target.DeviceType);

	private static Task<DtfxRun<DeviceProbeResultV2>> WaitAsync(DtfxHost host, SshLab lab, CancellationToken cancellationToken) =>
		host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME,
			NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION,
			new DeviceWaitInputV2(Target(lab)) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(2), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(2) },
			cancellationToken);
}
