// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What a connection through a jump host does when the device leg fails, is cancelled or is lost: which endpoint the failure names, and that neither connection is left open.
/// </summary>
public sealed class JumpHostFailureTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task DeviceAuthenticationFailure_NamesTheDevice_AndClosesBothConnections()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device.Port);
		SshOptions options = Options(bastion, device);

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshScenarioEndpoint.For(device).Request(password: "wrong-device-password-77aa"), Ct));

		Assert.True(failure.IsDeviceRefusal);
		Assert.Contains($"'{CarrierServer.HOST}:{device.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("jump host", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("wrong-device-password-77aa", failure.ToString(), StringComparison.Ordinal);
		await AssertNoSessionsAsync(bastion, device);
	}

	[Fact]
	public async Task DevicePinMismatch_ClosesBothConnections()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device.Port);
		SshOptions options = Options(bastion, device);
		options.HostKeyFingerprints[SshScenarioEndpoint.For(device).PinKey] = HostKeyMaterial.Create().FingerprintSha256;

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(device), Ct));

		await AssertNoSessionsAsync(bastion, device);
	}

	[Fact]
	public async Task BastionAuthenticationFailure_IsADeviceRefusal_AndTheDeviceIsNeverContacted()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device.Port);
		SshOptions options = JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), bastionPassword: "wrong-bastion-password-19bd");

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(device), Ct));

		Assert.True(failure.IsDeviceRefusal);
		Assert.Contains($"jump host '{CarrierServer.HOST}:{bastion.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.AcceptedConnections);
		await AssertNoSessionsAsync(bastion, device);
	}

	[Fact]
	public async Task BastionThatIsNotListening_IsAConnectionFailure_ThatNamesTheJumpHost()
	{
		int closed;
		using (LoopbackTarget probe = new(echo: false))
		{
			closed = probe.Port;
		}

		SshOptions options = new()
		{
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
			JumpHost = JumpHostAt(closed),
		};

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, 22), Ct));

		Assert.Contains($"jump host '{CarrierServer.HOST}:{closed}'", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CancelWhileTheBastionIsSilent_IsACancellation()
	{
		using LoopbackTarget silent = new(echo: false);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny, JumpHost = JumpHostAt(silent.Port) };

		Task<IDeviceTransport> connect = SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, 22), cancel.Token).AsTask();
		Assert.True(await StreamReading.PollAsync(() => silent.Accepted == 1, _bound, Ct), "The jump host was not contacted.");
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect.WaitAsync(_bound, Ct));
	}

	[Fact]
	public async Task CancelWhileTheDeviceIsSilent_IsACancellation_AndClosesTheBastionConnection()
	{
		using LoopbackTarget silent = new(echo: false);
		using CarrierServer bastion = StartBastion(silent.Port);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny, JumpHost = JumpHostAt(bastion.Port) };

		Task<IDeviceTransport> connect = SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port), cancel.Token).AsTask();
		Assert.True(await StreamReading.PollAsync(() => silent.Accepted == 1, _bound, Ct), "The device was not reached through the jump host.");
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect.WaitAsync(_bound, Ct));
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, Ct), "The connection to the jump host was left open.");
	}

	[Fact]
	public async Task SilentDeviceBehindTheBastion_IsATimeoutOfTheDevice_AndClosesTheBastionConnection()
	{
		using LoopbackTarget silent = new(echo: false);
		using CarrierServer bastion = StartBastion(silent.Port);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny, JumpHost = JumpHostAt(bastion.Port) };

		DeviceConnectTimeoutException failure = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port, connectionTimeout: TimeSpan.FromSeconds(4)), Ct));

		Assert.Contains($"'{CarrierServer.HOST}:{silent.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("jump host", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, Ct), "The connection to the jump host was left open.");
	}

	[Fact]
	public async Task Abort_ClosesBothConnections()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device.Port);
		await using IDeviceTransport transport = await SshHarness.Factory(Options(bastion, device)).CreateAsync(SshHarness.Request(device), Ct);

		((IAbortableTransport)transport).Abort();

		Assert.False(transport.IsAlive);
		await AssertNoSessionsAsync(bastion, device);
	}

	[Fact]
	public async Task LosingTheBastion_EndsTheDeviceTransport()
	{
		using CarrierServer device = new();
		using CarrierServer bastion = StartBastion(device.Port);
		await using IDeviceTransport transport = await SshHarness.Factory(Options(bastion, device)).CreateAsync(SshHarness.Request(device), Ct);
		await AuthenticationScenarios.AssertShellAnswersAsync(transport, Ct);

		Assert.Equal(1, bastion.DisconnectAll());

		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, _bound, Ct), "The transport still reports a live connection without its jump host.");
	}

	private static CarrierServer StartBastion(int targetPort) =>
		new(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == targetPort });

	private static SshOptions Options(CarrierServer bastion, CarrierServer device) =>
		JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device));

	private static SshJumpHostOptions JumpHostAt(int port) =>
		new() { Host = CarrierServer.HOST, Port = port, Username = CarrierServerOptions.DEFAULT_USER, Password = CarrierServerOptions.DEFAULT_PASSWORD };

	private static async Task AssertNoSessionsAsync(CarrierServer bastion, CarrierServer device)
	{
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, Ct), "The connection to the jump host was left open.");
		Assert.True(await device.WaitForNoSessionsAsync(_bound, Ct), "The connection to the device was left open.");
	}
}
