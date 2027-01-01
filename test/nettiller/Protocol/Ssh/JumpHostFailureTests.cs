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

	/// <summary>A refused device login names the device and closes both connections.</summary>
	[Fact]
	public async Task DeviceAuthenticationFailure_NamesTheDevice_AndClosesBothConnections()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device.Port, Ct);
		SshOptions options = Options(bastion, device);

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshScenarioEndpoint.For(device).Request(password: "wrong-device-password-77aa"), Ct));

		Assert.True(failure.IsDeviceRefusal);
		Assert.Contains($"'{CarrierServer.HOST}:{device.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("jump host", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("wrong-device-password-77aa", failure.ToString(), StringComparison.Ordinal);
		await AssertNoSessionsAsync(bastion, device, Ct);
	}

	/// <summary>A device host key that does not match its pin closes both connections.</summary>
	[Fact]
	public async Task DevicePinMismatch_ClosesBothConnections()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device.Port, Ct);
		SshOptions options = Options(bastion, device);
		options.HostKeyFingerprints[SshScenarioEndpoint.For(device).PinKey] = HostKeyMaterial.Create().FingerprintSha256;

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(device), Ct));

		await AssertNoSessionsAsync(bastion, device, Ct);
	}

	/// <summary>A refused jump host login is an authentication failure and the device is never contacted.</summary>
	[Fact]
	public async Task BastionAuthenticationFailure_IsADeviceRefusal_AndTheDeviceIsNeverContacted()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device.Port, Ct);
		SshOptions options = JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device), bastionPassword: "wrong-bastion-password-19bd");

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(device), Ct));

		Assert.True(failure.IsDeviceRefusal);
		Assert.Contains($"jump host '{CarrierServer.HOST}:{bastion.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.AcceptedConnections);
		await AssertNoSessionsAsync(bastion, device, Ct);
	}

	/// <summary>A jump host that is not listening is a connection failure that names it.</summary>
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

	/// <summary>Cancelling while the jump host is silent is reported as a cancellation.</summary>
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

	/// <summary>Cancelling while the device is silent closes the jump host connection.</summary>
	[Fact]
	public async Task CancelWhileTheDeviceIsSilent_IsACancellation_AndClosesTheBastionConnection()
	{
		using LoopbackTarget silent = new(echo: false);
		await using CarrierServer bastion = await StartBastionAsync(silent.Port, Ct);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny, JumpHost = JumpHostAt(bastion.Port) };

		Task<IDeviceTransport> connect = SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port), cancel.Token).AsTask();
		Assert.True(await StreamReading.PollAsync(() => silent.Accepted == 1, _bound, Ct), "The device was not reached through the jump host.");
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect.WaitAsync(_bound, Ct));
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, Ct), "The connection to the jump host was left open.");
	}

	/// <summary>A silent device behind the jump host times out as the device and closes the jump host connection.</summary>
	[Fact]
	public async Task SilentDeviceBehindTheBastion_IsATimeoutOfTheDevice_AndClosesTheBastionConnection()
	{
		using LoopbackTarget silent = new(echo: false);
		await using CarrierServer bastion = await StartBastionAsync(silent.Port, Ct);
		SshOptions options = new() { HostKeyVerification = SshHostKeyVerificationMode.AcceptAny, JumpHost = JumpHostAt(bastion.Port) };

		DeviceConnectTimeoutException failure = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(
			async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, silent.Port, connectionTimeout: TimeSpan.FromSeconds(4)), Ct));

		Assert.Contains($"'{CarrierServer.HOST}:{silent.Port}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("jump host", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, Ct), "The connection to the jump host was left open.");
	}

	/// <summary>Aborting the transport closes both connections.</summary>
	[Fact]
	public async Task Abort_ClosesBothConnections()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device.Port, Ct);
		await using IDeviceTransport transport = await SshHarness.Factory(Options(bastion, device)).CreateAsync(SshHarness.Request(device), Ct);

		((IAbortableTransport)transport).Abort();

		Assert.False(transport.IsAlive);
		await AssertNoSessionsAsync(bastion, device, Ct);
	}

	/// <summary>Losing the jump host ends the transport of the device.</summary>
	[Fact]
	public async Task LosingTheBastion_EndsTheDeviceTransport()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using CarrierServer bastion = await StartBastionAsync(device.Port, Ct);
		await using IDeviceTransport transport = await SshHarness.Factory(Options(bastion, device)).CreateAsync(SshHarness.Request(device), Ct);
		await AuthenticationScenarios.AssertShellAnswersAsync(transport, Ct);

		Assert.Equal(1, bastion.DisconnectAll());

		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, _bound, Ct), "The transport still reports a live connection without its jump host.");
	}

	private static Task<CarrierServer> StartBastionAsync(int targetPort, CancellationToken cancellationToken = default) =>
		CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == targetPort }, cancellationToken);

	private static SshOptions Options(CarrierServer bastion, CarrierServer device) =>
		JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device));

	private static SshJumpHostOptions JumpHostAt(int port) =>
		new() { Host = CarrierServer.HOST, Port = port, Username = CarrierServerOptions.DEFAULT_USER, Password = CarrierServerOptions.DEFAULT_PASSWORD };

	private static async Task AssertNoSessionsAsync(CarrierServer bastion, CarrierServer device, CancellationToken cancellationToken = default)
	{
		Assert.True(await bastion.WaitForNoSessionsAsync(_bound, cancellationToken), "The connection to the jump host was left open.");
		Assert.True(await device.WaitForNoSessionsAsync(_bound, cancellationToken), "The connection to the device was left open.");
	}
}
