// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The jump host against two in-process servers: a bastion that forwards to the device, and the device.
/// </summary>
public sealed class JumpHostTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Task<CarrierServer> StartBastionAsync(CarrierServer device, CancellationToken cancellationToken = default) =>
		CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == device.Port }, cancellationToken);

	[Fact]
	public async Task Device_AnswersThroughTheBastion_AndCloseEndsBothConnections()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device, TestContext.Current.CancellationToken);

		await JumpHostScenarios.ConnectsThroughTheBastionAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), () => bastion.ActiveSessions == 0 && device.ActiveSessions == 0, Ct);

		Assert.Equal([$"{CarrierServer.HOST}:{device.Port}"], bastion.ForwardRequests);
		Assert.Equal([CarrierServerOptions.DEFAULT_USER], device.Logins);
		Assert.Equal([CarrierServerOptions.DEFAULT_USER], bastion.Logins);
	}

	[Fact]
	public async Task DevicePin_Mismatch_IsRefused_WithTheKeyOfTheDevice()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device, TestContext.Current.CancellationToken);

		await JumpHostScenarios.DevicePinMismatchIsRefusedAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), HostKeyMaterial.Create().FingerprintSha256, Ct);

		Assert.Empty(device.Logins);
	}

	[Fact]
	public async Task BastionPin_Mismatch_IsRefused_AndTheDeviceIsNeverContacted()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device, TestContext.Current.CancellationToken);

		await JumpHostScenarios.BastionPinMismatchIsRefusedAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), HostKeyMaterial.Create().FingerprintSha256, () => device.AcceptedConnections, Ct);

		Assert.Empty(bastion.ForwardRequests);
	}

	[Fact]
	public async Task Strict_WithoutABastionPin_OpensNoSocket()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device, TestContext.Current.CancellationToken);

		await JumpHostScenarios.MissingBastionPinOpensNoSocketAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), () => bastion.AcceptedConnections, Ct);

		Assert.Equal(0, device.AcceptedConnections);
	}

	[Fact]
	public async Task BastionAuthenticationFailure_NamesTheJumpHost()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device, TestContext.Current.CancellationToken);

		await JumpHostScenarios.BastionAuthenticationFailureNamesTheJumpHostAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), Ct);
	}

	[Fact]
	public async Task BastionThatRefusesForwarding_IsAConnectionFailure_NotAHang()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device));
		Stopwatch watch = Stopwatch.StartNew();

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, device.Port, connectionTimeout: TimeSpan.FromSeconds(8)), Ct));

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"The refused forwarding took {watch.Elapsed.TotalSeconds:0.0} s to report.");
		Assert.Equal(0, device.AcceptedConnections);
	}
}
