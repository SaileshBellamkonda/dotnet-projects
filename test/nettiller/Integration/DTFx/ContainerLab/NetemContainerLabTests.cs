// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Netem;
using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Tests of <c>NetTiller/Device/RunCommands</c> through a jump host whose data link to the device is impaired with a real <c>netem</c> delay (<c>containerlab tools netem set</c>) on the device's side of the link.
/// </summary>
/// <remarks>
/// <para>
/// <b>These tests need a kernel capability, not just Docker.</b> A netem impairment is a kernel qdisc (<c>sch_netem</c>). The lab fixture probes the host once (see <see cref="NetemProbe"/> for the three observations)
/// and every test SKIPS with the probe's reason when the host cannot impair a link; the tests skip, never fail, on such a machine (a kernel without <c>sch_netem</c>; Rancher Desktop's WSL2 kernel loaded it when last checked, but it can be absent after a WSL restart). They run, and must pass,
/// wherever the kernel has it.
/// </para>
/// <para>
/// The delay is applied to the device's egress, so every round trip across the link takes that much longer; the SSH handshake through the bastion needs several round trips. Each test owns one data link and resets
/// its impairment when it is done.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Netem")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetemContainerLabTests(NetemLab labFixture) : IClassFixture<NetemLab>
{
	/// <summary>A moderate delay on the data link (well below every timeout) only slows the run down: the commands still run on the device, and the delay really is on the path.</summary>
	[Fact]
	public async Task RunAsync_ModerateDelayOnTheDataLink_StillRunsTheCommandsOnTheDevice()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		Assert.SkipWhen(labFixture.SkipReason is not null, labFixture.SkipReason ?? string.Empty);
		const int link = NetemLab.MODERATE_LINK;
		const int delayMilliseconds = 100;

		await lab.SetNetemAsync(BastionLab.DEVICE, BastionLab.Interface(link), new ContainerLabNetemOptions { Delay = "100ms" }, cancellationToken);
		try
		{
			double? roundTrip = await NetemProbe.MeasureAsync(lab, BastionLab.BASTION, BastionLab.DeviceAddress(link), cancellationToken);
			Assert.NotNull(roundTrip);
			Assert.True(roundTrip >= delayMilliseconds / 2.0, $"The link is not delayed: a ping across it averaged {roundTrip:F1} ms.");

			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab, link), cancellationToken);
			DeviceRunInputV2 input = new(BastionLab.Target(link), new CommandRunSpecV2(["hostname"]));

			(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
				NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);
			Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
			Assert.NotNull(result.Commands);
			Assert.Equal(BastionLab.DEVICE, Assert.Single(result.Commands!.Results).Output?.Trim());
		}
		finally
		{
			await lab.ResetNetemAsync(BastionLab.DEVICE, BastionLab.Interface(link), CancellationToken.None);
		}
	}

	/// <summary>A delay far above the connection and read timeouts makes the connection time out: the run fails with the timeout code, within the timeouts and not after a hang.</summary>
	[Fact]
	public async Task RunAsync_DelayAboveTheConnectionAndReadTimeouts_FailsWithTheTimeoutCode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		Assert.SkipWhen(labFixture.SkipReason is not null, labFixture.SkipReason ?? string.Empty);
		const int link = NetemLab.HIGH_LINK;

		await lab.SetNetemAsync(BastionLab.DEVICE, BastionLab.Interface(link), new ContainerLabNetemOptions { Delay = "3000ms" }, cancellationToken);
		try
		{
			NetTillerOptions options = labFixture.Options(lab, link);
			options.ConnectionTimeout = TimeSpan.FromSeconds(2);
			options.ReadTimeout = TimeSpan.FromSeconds(2);
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(options, cancellationToken);
			DeviceRunInputV2 input = new(BastionLab.Target(link), new CommandRunSpecV2(["hostname"])) { Retry = new DeviceRetryPolicyV2 { MaxAttempts = 1 } };

			long start = Stopwatch.GetTimestamp();
			(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
				NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);
			TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);
			Assert.Equal(DeviceOutcome.Failed, result!.Outcome);
			Assert.Equal(DeviceErrorCodes.TIMEOUT, result.ErrorCode);
			Assert.Null(result.Commands);
			Assert.True(elapsed < TimeSpan.FromSeconds(60), $"The run took {elapsed.TotalSeconds:F1} s: a delay above the timeouts must end the run at the timeouts, not hang.");
		}
		finally
		{
			await lab.ResetNetemAsync(BastionLab.DEVICE, BastionLab.Interface(link), CancellationToken.None);
		}
	}
}
