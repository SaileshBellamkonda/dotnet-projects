// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// End-to-end tests of the real <c>NetTiller/Device/RunCommands</c> and <c>NetTiller/Device/WaitUntilReachable</c> orchestrations through a real jump host: the device (<c>dev</c>) is an OpenSSH server in a containerlab node that
/// publishes no port, so the only way to it is the bastion's SSH tunnel and, behind it, a real veth data link between the two nodes (<see cref="BastionLab"/>).
/// </summary>
/// <remarks>
/// <para>
/// Every test pins BOTH hops with <see cref="SshHostKeyVerificationMode.Strict"/> (the bastion under its published endpoint, the device under its address on the data link) and gives each hop its own password, so a
/// connection that works has authenticated the bastion with the jump host's credential and the device with the domain's. The target is the device's address on the data link (for example <c>192.0.2.2:2222</c>), which
/// the host running the tests cannot even route to: the bastion's <c>sshd</c> opens that connection from inside the lab, across the link. A test that cuts the link therefore cuts the only path to the device.
/// </para>
/// <para>
/// Each test owns one data link (see <see cref="JumpHostLab"/>), cuts and restores it from the device's side with <c>ip link set</c>, and learns when to act from the device or the orchestration's history, never from a sleep.
/// The secrecy scan of <see cref="NetTillerWorkerHost"/> runs on every finished orchestration and covers both passwords.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "JumpHost")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JumpHostContainerLabTests(JumpHostLab labFixture) : IClassFixture<JumpHostLab>
{
	private const string CONNECTION_TEST_ACTIVITY = "NetTiller/Connection/Test";

	private static readonly TimeSpan _historyTimeout = TimeSpan.FromSeconds(120);

	/// <summary>A command run through the bastion lands on the device behind it: its host name, its address on the data link and the established connection from the bastion's address prove the hop crossed the link.</summary>
	[Fact]
	public async Task RunAsync_CommandsThroughTheBastionWithBothHopsPinned_RunOnTheDeviceAcrossTheDataLink()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int link = JumpHostLab.RUN_LINK;

		NetTillerOptions options = labFixture.Options(lab, link);
		SshOptions ssh = LabSshSettings.For(options);
		Assert.Equal(SshHostKeyVerificationMode.Strict, ssh.HostKeyVerification);
		Assert.Equal(2, ssh.HostKeyFingerprints.Count);
		Assert.NotNull(ssh.JumpHost);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(options, cancellationToken);
		DeviceRunInputV2 input = new(BastionLab.Target(link), new CommandRunSpecV2(["hostname", $"ip -o -4 addr show dev {BastionLab.Interface(link)}", "netstat -tn"]));

		(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		Assert.Null(result.ErrorCode);
		Assert.Equal(BastionLab.DEVICE, result.DeviceName);
		Assert.NotNull(result.Commands);
		Assert.True(result.Commands!.AllSucceeded());
		Assert.Equal(3, result.Commands.Results.Count);
		Assert.Equal(BastionLab.DEVICE, result.Commands.Results[0].Output?.Trim());
		Assert.Contains($"{BastionLab.DeviceAddress(link)}/30", result.Commands.Results[1].Output, StringComparison.Ordinal);
		Assert.Matches($@"{Regex.Escape(BastionLab.DeviceAddress(link))}:{ClabLabs.OPEN_SSH_PORT}\s+{Regex.Escape(BastionLab.BastionAddress(link))}:\d+\s+ESTABLISHED", result.Commands.Results[2].Output ?? string.Empty);
	}

	/// <summary>With the data link cut before the run, the device cannot be reached through the bastion: the run fails promptly with a connect error code, instead of hanging.</summary>
	[Fact]
	public async Task RunAsync_DataLinkCutBeforeTheRun_FailsWithAConnectErrorWithoutHanging()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int link = JumpHostLab.CUT_LINK;

		await ClabLabs.SetLinkAsync(lab, BastionLab.DEVICE, BastionLab.Interface(link), up: false, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, BastionLab.BASTION, BastionLab.Interface(link), ClabLabs.INTERFACE_NO_CARRIER, TimeSpan.FromSeconds(60), cancellationToken);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab, link), cancellationToken);
		DeviceRunInputV2 input = new(BastionLab.Target(link), new CommandRunSpecV2(["hostname"])) { Retry = new DeviceRetryPolicyV2 { MaxAttempts = 1 } };

		long start = Stopwatch.GetTimestamp();
		(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);
		TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Failed, result!.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, result.ErrorCode);
		Assert.False(NetTillerFailure.IsNonRetriableCode(result.ErrorCode));
		Assert.Null(result.Commands);
		Assert.True(elapsed < TimeSpan.FromSeconds(60), $"The run took {elapsed.TotalSeconds:F1} s: a cut link must fail within the connection timeout, not hang.");
	}

	/// <summary>
	/// The wait starts with the data link cut, retries on a durable timer while the device is unreachable, and ends connected once the link is restored: the history shows a failed probe and its retry timer before the
	/// link comes back, and a later probe that succeeds.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_LinkRestoredAfterAFailedProbe_EndsConnectedThroughTheBastion()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int link = JumpHostLab.WAIT_LINK;

		await ClabLabs.SetLinkAsync(lab, BastionLab.DEVICE, BastionLab.Interface(link), up: false, cancellationToken);
		_ = await ClabLabs.WaitForInterfaceAsync(lab, BastionLab.BASTION, BastionLab.Interface(link), ClabLabs.INTERFACE_NO_CARRIER, TimeSpan.FromSeconds(60), cancellationToken);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab, link), cancellationToken);
		DeviceWaitInputV2 input = new(BastionLab.Target(link))
		{
			Interval = TimeSpan.FromSeconds(2),
			BackoffCoefficient = 1.0,
			MaxInterval = TimeSpan.FromSeconds(2),
			Timeout = TimeSpan.FromMinutes(3),
		};
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input);

		// One probe has failed (a retriable code) and the retry timer is running: only now bring the link back.
		_ = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.Completed(CONNECTION_TEST_ACTIVITY) >= 1 && history.Count(ClabHistory.TIMER_CREATED) >= 1,
			_historyTimeout,
			"a failed probe and the retry timer",
			cancellationToken);
		await ClabLabs.SetLinkAsync(lab, BastionLab.DEVICE, BastionLab.Interface(link), up: true, cancellationToken);

		(OrchestrationState state, DeviceProbeResultV2? probe) = await host.WaitAsync<DeviceProbeResultV2>(instance, cancellationToken: cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(probe);
		Assert.True(probe!.Connected);
		Assert.Null(probe.ErrorCode);
		Assert.Equal(BastionLab.DeviceAddress(link), probe.Host);
		Assert.Equal(ClabLabs.OPEN_SSH_PORT, probe.Port);
		Assert.True(probe.Duration >= TimeSpan.FromSeconds(2), $"The wait ended after {probe.Duration.TotalSeconds:F1} s, before one retry interval.");

		ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
		Assert.NotNull(history);
		Assert.True(history!.Scheduled(CONNECTION_TEST_ACTIVITY) >= 2, "The first probe failed, so a second one must have been scheduled.");
		Assert.True(history.Count(ClabHistory.TIMER_CREATED) >= 1);
		Assert.Equal(0, history.Count(ClabHistory.TASK_FAILED));

		// The wait retried because the first probe's code (the cut link's) is a retriable one.
		Assert.Contains(DeviceErrorCodes.CONNECT_FAILED, FirstCompletedResult(history, CONNECTION_TEST_ACTIVITY), StringComparison.Ordinal);
	}

	/// <summary>
	/// A device whose host key does not match its pin is not worth waiting for: the non-retriable <c>HostKeyRejected</c> code ends the wait after the first probe, long before its timeout. The probe carries the failure
	/// data of the library: category <c>HostKeyRejected</c>, not retriable.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WrongDevicePin_EndsAtOnceWithTheNonRetriableHostKeyCode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int link = JumpHostLab.WRONG_PIN_LINK;
		TimeSpan timeout = TimeSpan.FromMinutes(5);

		// A well-formed fingerprint of a real key that is not the device's: the bastion's.
		NetTillerOptions options = labFixture.Options(lab, link, deviceFingerprint: labFixture.BastionFingerprint);
		Assert.NotEqual(labFixture.DeviceFingerprint, labFixture.BastionFingerprint);

		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(options, cancellationToken);
		DeviceWaitInputV2 input = new(BastionLab.Target(link))
		{
			Interval = TimeSpan.FromSeconds(2),
			BackoffCoefficient = 1.0,
			MaxInterval = TimeSpan.FromSeconds(2),
			Timeout = timeout,
		};

		long start = Stopwatch.GetTimestamp();
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input);
		(OrchestrationState state, DeviceProbeResultV2? probe) = await host.WaitAsync<DeviceProbeResultV2>(instance, cancellationToken: cancellationToken);
		TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(probe);
		Assert.False(probe!.Connected);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, probe.ErrorCode);
		Assert.True(NetTillerFailure.IsNonRetriableCode(probe.ErrorCode));
		Assert.Equal(DeviceFailureKind.HostKeyRejected, probe.FailureKind);
		Assert.False(probe.IsRetriable);
		Assert.True(elapsed < TimeSpan.FromSeconds(60), $"The wait took {elapsed.TotalSeconds:F1} s: a non-retriable code must end it at once, not run to the {timeout.TotalMinutes:F0} minute timeout.");

		ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
		Assert.NotNull(history);
		Assert.Equal(1, history!.Scheduled(CONNECTION_TEST_ACTIVITY));
		Assert.Equal(0, history.Count(ClabHistory.TIMER_CREATED));
	}

	/// <summary>Reads the serialized result of the first completed activity of one operation.</summary>
	private static string FirstCompletedResult(ClabHistory history, string operation)
	{
		HashSet<int> scheduled = [.. history.Events.Where(entry => entry.Type == ClabHistory.TASK_SCHEDULED && entry.Name?.EndsWith(operation, StringComparison.Ordinal) == true).Select(static entry => entry.EventId)];
		ClabHistory.Entry? completed = history.Events.FirstOrDefault(entry => entry.Type == ClabHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId));
		Assert.NotNull(completed);
		return completed!.Result ?? string.Empty;
	}
}
