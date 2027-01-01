// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Files;

using static GoldBull.NetTiller.Protocol.Ssh.ScpScript;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The connection without a shell against the in-process server: it is authenticated like any other connection, opens no channel of its own, and carries the exec channel of a file transfer on a device
/// that accepts one channel per connection.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ChannelOnlyConnectTests
{
	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTransportRequest Request(string host, int port, string? password = CarrierServerOptions.DEFAULT_PASSWORD, bool openShell = false) =>
		new()
		{
			Host = host,
			Port = port,
			DeviceType = "cisco_ios",
			Username = CarrierServerOptions.DEFAULT_USER,
			Password = password,
			ConnectionTimeout = TimeSpan.FromSeconds(20),
			SessionCloseTimeout = TimeSpan.FromSeconds(10),
			OpenShell = openShell,
		};

	private static DeviceTransportRequest Request(CarrierServer server, bool openShell = false) => Request(CarrierServer.HOST, server.Port, openShell: openShell);

	private static async Task<SshChannelOnlyTransport> ConnectAsync(CarrierServer server, Action<SshOptions>? configure = null)
	{
		SshOptions options = SshHarness.Pinned(server);
		configure?.Invoke(options);
		IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(Request(server), Ct);
		return Assert.IsType<SshChannelOnlyTransport>(transport);
	}

	#region The connection

	[Fact]
	public async Task Connect_WithoutAShell_AuthenticatesAndOpensNoChannel()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await using SshChannelOnlyTransport transport = await ConnectAsync(server);

		Assert.Equal([CarrierServerOptions.DEFAULT_USER], server.Logins);
		Assert.Equal(0, server.ShellsOpened);
		Assert.Equal(0, server.ChannelRequests);
		Assert.Empty(server.PtyRequests);
		Assert.Equal(0, transport.Connection.OpenChannels);
		Assert.True(transport.IsAlive);
		Assert.Equal(server.FingerprintSha256, transport.Details.HostKeyFingerprintSha256);
	}

	[Fact]
	public async Task Connect_WithAShell_StillOpensTheShell()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = SshHarness.Pinned(server);

		await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(Request(server, openShell: true), Ct);

		_ = Assert.IsType<SshShellTransport>(transport);
		Assert.Equal(1, server.ShellsOpened);
	}

	[Fact]
	public async Task Transport_WithoutAShell_HasNothingToWriteOrRead_AndClosesOnce()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshChannelOnlyTransport transport = await ConnectAsync(server);

		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await transport.WriteAsync("show version\n", Ct));
		string read = transport.ReadAvailable();
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		await transport.DisposeAsync();
		await transport.DisposeAsync();

		Assert.Equal("This connection carries no interactive channel to write to.", refused.Message);
		Assert.Empty(read);
		Assert.False(data);
		Assert.False(transport.IsAlive);
		Assert.True(await StreamReading.PollAsync(() => server.ActiveSessions == 0, TimeSpan.FromSeconds(10), Ct), "The connection stayed open after the transport was disposed.");
	}

	[Fact]
	public async Task Capabilities_AreOfferedForAConnectionWithoutAShell_LikeForOneWithAShell()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshChannelOnlyTransport transport = await ConnectAsync(server);

		ISshChannelProvider? channels = await new SshChannelCapabilityProvider().TryProvideAsync(new TransportContext(transport), Ct);
		IFileTransferProvider? files = await new ScpCapabilityProvider().TryProvideAsync(new TransportContext(transport), Ct);

		Assert.Same(transport.Channels, channels);
		Assert.Equal("scp", Assert.IsType<ScpFileTransferProvider>(files).Protocol);
	}

	/// <summary>Verifies that the neutral channel provider is offered over a connection without a shell, with the whole budget of the connection.</summary>
	[Fact]
	public async Task NeutralChannelProvider_IsOfferedForAConnectionWithoutAShell()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshChannelOnlyTransport transport = await ConnectAsync(server, static options => options.MaxConcurrentChannels = 3);

		IDeviceChannelProvider? channels = await new SshDeviceChannelCapabilityProvider().TryProvideAsync(new TransportContext(transport), Ct);

		Assert.NotNull(channels);
		Assert.Equal(3, channels.Capabilities.MaxConcurrentChannels);
		Assert.Equal(0, server.ChannelRequests);
	}

	#endregion

	#region Same connect as any other

	[Fact]
	public async Task Connect_WithoutAShell_WithAWrongPassword_FailsLikeAnyConnect_AndNamesNoSecret()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		const string wrong = "not-the-password-9f3a";

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(Request(CarrierServer.HOST, server.Port, wrong), Ct));

		Assert.DoesNotContain(wrong, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(CarrierServerOptions.DEFAULT_PASSWORD, failure.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, server.ShellsOpened);
	}

	[Fact]
	public async Task Connect_WithoutAShell_UnderStrictVerificationAndWithoutAPin_OpensNoSocket()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(new SshOptions()).CreateAsync(Request(server), Ct));

		Assert.Equal(0, server.AcceptedConnections);
	}

	[Fact]
	public async Task Connect_WithoutAShell_WithAWrongPin_IsRefusedWithTheKeyOfTheDevice()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = SshHarness.Pinned(CarrierServer.HOST, server.Port, HostKeyMaterial.Create().FingerprintSha256);

		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(async () => await SshHarness.Factory(options).CreateAsync(Request(server), Ct));

		Assert.Contains(server.FingerprintSha256, failure.Message, StringComparison.Ordinal);
		Assert.Empty(server.Logins);
	}

	[Fact]
	public async Task Connect_WithoutAShell_ThroughAJumpHost_CarriesTheFileChannelOnTheDevice()
	{
		await using CarrierServer device = await CarrierServer.StartAsync(new CarrierServerOptions { MaxChannelsPerConnection = 1, ExecHandler = new ScpScript().Handle }, cancellationToken: Ct);
		await using CarrierServer bastion = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == device.Port }, cancellationToken: Ct);
		SshOptions options = JumpHostScenarios.Options(SshScenarioEndpoint.For(bastion), SshScenarioEndpoint.For(device));

		IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(Request(device), Ct);
		try
		{
			SshChannelOnlyTransport channelOnly = Assert.IsType<SshChannelOnlyTransport>(transport);
			using MemoryStream content = new(_archive);
			FileTransferResult result = await new ScpFileTransferProvider(channelOnly.Channels, TimeProvider.System).TransferAsync(FileTransferDirection.Put, "/srv/a.bin", content, null, Ct);

			Assert.Equal(_archive.Length, result.BytesTransferred);
			Assert.Equal([$"{CarrierServer.HOST}:{device.Port}"], bastion.ForwardRequests);
			Assert.Equal(0, device.ShellsOpened);
			Assert.Equal(["scp -t /srv/a.bin"], device.ExecRequests);
		}
		finally
		{
			await transport.DisposeAsync();
		}

		Assert.True(await StreamReading.PollAsync(() => bastion.ActiveSessions == 0 && device.ActiveSessions == 0, TimeSpan.FromSeconds(10), Ct), "A connection to the bastion or the device was left open.");
	}

	[Fact]
	public async Task Dispose_WithAChannelOpen_EndsTheConnectionWithinASecond()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshChannelOnlyTransport transport = await ConnectAsync(server);
		ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: Ct);
		Stopwatch watch = Stopwatch.StartNew();

		await transport.DisposeAsync();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"The disposal took {watch.Elapsed.TotalSeconds:0.0} s.");
		Assert.True(await StreamReading.PollAsync(() => server.ActiveSessions == 0, TimeSpan.FromSeconds(10), Ct), "The connection stayed open after the transport was disposed.");
		await channel.DisposeAsync();
	}

	#endregion

	#region A device that accepts one channel per connection

	[Fact]
	public async Task OnADeviceWithOneChannelPerConnection_AConnectionWithoutAShell_CarriesTheFileTransfer()
	{
		ScpScript script = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { MaxChannelsPerConnection = 1, ExecHandler = script.Handle }, cancellationToken: Ct);
		await using SshChannelOnlyTransport transport = await ConnectAsync(server);
		using MemoryStream content = new(_archive);

		FileTransferResult result = await new ScpFileTransferProvider(transport.Channels, TimeProvider.System).TransferAsync(FileTransferDirection.Put, "/var/tmp/backup.tgz", content, null, Ct);

		Assert.Equal(_archive.Length, result.BytesTransferred);
		ReceivedFile received = Assert.Single(script.Uploads);
		Assert.Equal(_archive, received.Content);
		Assert.Empty(server.RefusedChannels);
		Assert.Equal(0, server.ShellsOpened);
	}

	[Fact]
	public async Task OnADeviceWithOneChannelPerConnection_AConnectionWithAShell_HasNoRoomForTheFileChannel()
	{
		ScpScript script = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { MaxChannelsPerConnection = 1, ExecHandler = script.Handle }, cancellationToken: Ct);
		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(Request(server, openShell: true), Ct);
		SshShellTransport shell = Assert.IsType<SshShellTransport>(transport);
		using MemoryStream content = new(_archive);

		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => new ScpFileTransferProvider(shell.Channels, TimeProvider.System).TransferAsync(FileTransferDirection.Put, "/var/tmp/backup.tgz", content, null, Ct));

		Assert.Equal("The SCP upload failed. The device ended the channel before the transfer started.", failure.Message);
		Assert.Equal(["exec"], server.RefusedChannels);
		Assert.Empty(script.Uploads);
	}

	#endregion

	private sealed class TransportContext(IDeviceTransport transport) : DeviceCapabilityContext
	{
		public override string DeviceType => "cisco_ios";

		public override TransportDescriptor Transport { get; } = TransportDescriptor.ForSshLike();

		public override IDeviceTransport DeviceTransport => transport;

		public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
			where TCapability : class => ValueTask.FromResult<TCapability?>(null);
	}
}
