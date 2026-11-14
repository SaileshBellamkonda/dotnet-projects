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

	private static CarrierServer StartBastion(CarrierServer device) =>
		new(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == device.Port });

	[Fact]
	public async Task Device_AnswersThroughTheBastion_AndCloseEndsBothConnections()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device);

		await JumpHostScenarios.ConnectsThroughTheBastionAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), () => bastion.ActiveSessions == 0 && device.ActiveSessions == 0, Ct);

		Assert.Equal([$"{CarrierServer.HOST}:{device.Port}"], bastion.ForwardRequests);
		Assert.Equal([CarrierServerOptions.DEFAULT_USER], device.Logins);
		Assert.Equal([CarrierServerOptions.DEFAULT_USER], bastion.Logins);
	}

	[Fact]
	public async Task DevicePin_Mismatch_IsRefused_WithTheKeyOfTheDevice()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device);

		await JumpHostScenarios.DevicePinMismatchIsRefusedAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), HostKeyMaterial.Create().FingerprintSha256, Ct);

		Assert.Empty(device.Logins);
	}

	[Fact]
	public async Task BastionPin_Mismatch_IsRefused_AndTheDeviceIsNeverContacted()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device);

		await JumpHostScenarios.BastionPinMismatchIsRefusedAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), HostKeyMaterial.Create().FingerprintSha256, () => device.AcceptedConnections, Ct);

		Assert.Empty(bastion.ForwardRequests);
	}

	[Fact]
	public async Task Strict_WithoutABastionPin_OpensNoSocket()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device);

		await JumpHostScenarios.MissingBastionPinOpensNoSocketAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), () => bastion.AcceptedConnections, Ct);

		Assert.Equal(0, device.AcceptedConnections);
	}

	[Fact]
	public async Task BastionAuthenticationFailure_NamesTheJumpHost()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device);

		await JumpHostScenarios.BastionAuthenticationFailureNamesTheJumpHostAsync(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), Ct);
	}

	[Fact]
	public async Task BastionThatRefusesForwarding_IsAConnectionFailure_NotAHang()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = new();
		SshOptions options = JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device));
		Stopwatch watch = Stopwatch.StartNew();

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, device.Port, connectionTimeout: TimeSpan.FromSeconds(8)), Ct));

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"The refused forwarding took {watch.Elapsed.TotalSeconds:0.0} s to report.");
		Assert.Equal(0, device.AcceptedConnections);
	}
}
