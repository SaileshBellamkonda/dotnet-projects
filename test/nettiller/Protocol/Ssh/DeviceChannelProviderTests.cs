// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Testing.Contracts;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>Tests of the neutral channel contract (<see cref="IDeviceChannelProvider"/>) as the SSH package provides it.</summary>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceChannelProviderTests
{
	private const string DEVICE_TYPE = "cisco_ios";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Verifies that a lease over SSH offers the neutral provider, and that its capabilities are those of the connection: commands and forwarding, no service, the budget of the options.</summary>
	[Fact]
	public async Task Lease_OverSsh_OffersTheProvider_WithTheCapabilitiesOfTheConnection()
	{
		await using ScriptedDeviceHost host = await ScriptedDeviceHost.StartAsync(DEVICE_TYPE, configureSsh: static options => options.MaxConcurrentChannels = 3, cancellationToken: Ct);
		await using DeviceSessionLease lease = await host.Devices.OpenAsync(host.Target, cancellationToken: Ct);

		IDeviceChannelProvider? channels = await lease.GetCapabilityAsync<IDeviceChannelProvider>(Ct);

		Assert.NotNull(channels);
		Assert.Equal(new DeviceChannelCapabilities { SupportsCommand = true, SupportsForward = true, SupportsService = false, MaxConcurrentChannels = 3 }, channels.Capabilities);
	}

	/// <summary>Verifies that a transport of another protocol gets no provider.</summary>
	[Fact]
	public async Task CapabilityProvider_OffersNothingForAnotherTransport()
	{
		await using ForeignTransport transport = new();

		IDeviceChannelProvider? channels = await new SshDeviceChannelCapabilityProvider().TryProvideAsync(new ContractCapabilityContext(transport), Ct);

		Assert.Null(channels);
	}

	/// <summary>Verifies that a command is an exec request, and that its output, error stream and exit status are those of the SSH channel.</summary>
	[Fact]
	public async Task Command_IsAnExecRequest_WithItsOutputAndExitStatus()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);

		await using IDeviceChannel echo = await channels.OpenAsync(DeviceChannelRequest.ForCommand("echo hello there"), Ct);
		string output = await StreamReading.ReadTextToEndAsync(echo.Stream, TimeSpan.FromSeconds(20), Ct);
		DeviceChannelExit ended = await echo.WaitForExitAsync(Ct);
		await using IDeviceChannel failed = await channels.OpenAsync(DeviceChannelRequest.ForCommand("exit 7"), Ct);
		DeviceChannelExit status = await failed.WaitForExitAsync(Ct);

		Assert.Equal(DeviceChannelKind.Command, echo.Kind);
		Assert.NotNull(echo.ErrorStream);
		Assert.Equal("hello there\n", output);
		Assert.Equal(new DeviceChannelExit(0, null), ended);
		Assert.Equal(7, status.Status);
		Assert.Equal(["echo hello there", "exit 7"], server.ExecRequests);
	}

	/// <summary>Verifies that a forward is a direct-TCP channel to the host and port of the request, with no error stream and no exit status.</summary>
	[Fact]
	public async Task Forward_IsADirectTcpChannelToTheHostAndPort()
	{
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);

		await using IDeviceChannel forward = await channels.OpenAsync(DeviceChannelRequest.ForForward(CarrierServer.HOST, target.Port), Ct);
		await forward.Stream.WriteAsync("ping"u8.ToArray(), Ct);
		byte[] echoed = new byte[4];
		await forward.Stream.ReadExactlyAsync(echoed, Ct);
		await forward.CompleteWritingAsync(Ct);
		DeviceChannelExit ended = await forward.WaitForExitAsync(Ct);

		Assert.Equal(DeviceChannelKind.Forward, forward.Kind);
		Assert.Null(forward.ErrorStream);
		Assert.Equal("ping"u8.ToArray(), echoed);
		Assert.Equal(default, ended);
		Assert.Equal([$"{CarrierServer.HOST}:{target.Port}"], server.ForwardRequests);
	}

	/// <summary>Verifies that the buffer limit of a request reaches the SSH channel.</summary>
	[Fact]
	public async Task MaxBufferedBytes_OfTheRequest_LimitsTheChannel()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);

		await using IDeviceChannel flood = await channels.OpenAsync(DeviceChannelRequest.ForCommand("flood 65536") with { MaxBufferedBytes = 512 }, Ct);
		DeviceOutputLimitExceededException exceeded = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(
			async () => await StreamReading.ReadTextToEndAsync(flood.Stream, TimeSpan.FromSeconds(20), Ct));

		Assert.Equal(512, exceeded.Limit);
	}

	/// <summary>Verifies that a service channel is refused with a fixed text, before anything is sent and without taking a place in the budget.</summary>
	[Fact]
	public async Task Service_IsRefused_WithoutNetworkAccess()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		int requests = server.ChannelRequests;
		int open = transport.Connection.OpenChannels;

		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await channels.OpenAsync(DeviceChannelRequest.ForService("netconf"), Ct));

		Assert.Equal("This SSH transport has no service channel: the SSH library behind it offers none.", refused.Message);
		Assert.Equal(requests, server.ChannelRequests);
		Assert.Equal(open, transport.Connection.OpenChannels);
	}

	/// <summary>Verifies that a request that cannot be opened is refused before it takes a place in the budget, and that the message does not repeat its value.</summary>
	[Fact]
	public async Task Open_WithAnInvalidRequest_Throws_BeforeTheBudgetIsTouched()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		int open = transport.Connection.OpenChannels;

		ArgumentException blank = await Assert.ThrowsAsync<ArgumentException>(async () => await channels.OpenAsync(new() { Kind = DeviceChannelKind.Command, Value = " " }, Ct));
		ArgumentException address = await Assert.ThrowsAsync<ArgumentException>(async () => await channels.OpenAsync(new() { Kind = DeviceChannelKind.Forward, Value = "no-port" }, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await channels.OpenAsync(null!, Ct));

		Assert.Equal("request", blank.ParamName);
		Assert.DoesNotContain("no-port", address.Message, StringComparison.Ordinal);
		Assert.Equal(open, transport.Connection.OpenChannels);
	}

	/// <summary>Verifies that the streams of a channel work in every synchronous and array form, that disposing one leaves the channel open, and that they cannot seek.</summary>
	[Fact]
	[SuppressMessage("Performance", "CA1835:Prefer the memory-based overloads", Justification = "The array overloads are what the test is about.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous forms are what the test is about.")]
	public async Task Streams_WorkInEveryForm_AndCannotSeek()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		await using IDeviceChannel channel = await channels.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Ct);
		Stream stream = channel.Stream;

		stream.Write("ab"u8.ToArray(), 0, 2);
		stream.Write("cd"u8);
		await stream.WriteAsync("ef".Select(static c => (byte)c).ToArray(), 0, 2, Ct);
		stream.Flush();
		await stream.FlushAsync(Ct);
		byte[] echoed = new byte[6];
		_ = stream.Read(echoed, 0, 1);
		_ = stream.Read(echoed.AsSpan(1, 1));
		await stream.ReadExactlyAsync(echoed.AsMemory(2, 2), Ct);
		for (int at = 4; at < echoed.Length;)
		{
			at += await stream.ReadAsync(echoed, at, echoed.Length - at, Ct);
		}

		Assert.Equal("abcdef"u8.ToArray(), echoed);
		Assert.True(stream is { CanRead: true, CanWrite: true, CanSeek: false });
		Assert.False(channel.ErrorStream!.CanWrite);
		_ = Assert.Throws<NotSupportedException>(() => stream.Length);
		_ = Assert.Throws<NotSupportedException>(() => stream.Position);
		_ = Assert.Throws<NotSupportedException>(() => stream.Position = 0);
		_ = Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		_ = Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
	}

	/// <summary>Verifies that both streams of a channel fail as a connection failure once the connection was closed, where the SSH streams only end.</summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2022:Avoid inexact read", Justification = "The read is expected to fail.")]
	public async Task Streams_AfterTheConnectionWasClosed_AreConnectionFailures()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		await using IDeviceChannel channel = await channels.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Ct);
		await transport.DisposeAsync();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.Stream.ReadAsync(new byte[1], Ct));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.ErrorStream!.ReadAsync(new byte[1], Ct));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.Stream.WriteAsync(new byte[1], Ct));
		_ = Assert.Throws<DeviceConnectionException>(() => channel.Stream.Read(new byte[1], 0, 1));
		Assert.Equal(0, await channel.Stream.ReadAsync(Memory<byte>.Empty, Ct));
	}

	/// <summary>
	/// Verifies what the end of a command stream means while the connection still reports up, as it does for a moment when it is taken down: a command that was cut off is a connection failure, and one that still
	/// runs or was disposed is an ordinary end.
	/// </summary>
	/// <param name="outcome">The type of the exception that asking the command how it ended throws.</param>
	/// <param name="lost">Whether the end of the stream is a connection failure.</param>
	[Theory]
	[InlineData(typeof(DeviceConnectionException), true)]
	[InlineData(typeof(OperationCanceledException), false)]
	[InlineData(typeof(ObjectDisposedException), false)]
	[SuppressMessage("Reliability", "CA2022:Avoid inexact read", Justification = "The end of the stream is what the test asks for.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The neutral channel owns the channel and disposes it.")]
	public async Task EndOfACommandStream_WhileTheConnectionReportsUp_FollowsHowTheCommandEnded(Type outcome, bool lost)
	{
		Exception failure = outcome == typeof(DeviceConnectionException) ? new DeviceConnectionException("Cut off.")
			: outcome == typeof(ObjectDisposedException) ? new ObjectDisposedException(nameof(ISshChannel))
			: new OperationCanceledException();
		await using SshDeviceChannel channel = new(new EndedChannel(failure), DeviceChannelKind.Command, static () => true);

		Exception? read = await Record.ExceptionAsync(async () => await channel.Stream.ReadAsync(new byte[1], Ct));
		Exception? write = await Record.ExceptionAsync(async () => await channel.Stream.WriteAsync(new byte[1], Ct));

		Assert.Equal(lost, read is DeviceConnectionException);
		Assert.Equal(lost, write is DeviceConnectionException);
	}

	/// <summary>Verifies that a forward that the device ends, the connection being up, ends its stream without a failure.</summary>
	[Fact]
	public async Task Forward_ThatTheDeviceEnds_EndsTheStream()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = static (_, _) => false }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		await using IDeviceChannel forward = await channels.OpenAsync(DeviceChannelRequest.ForForward(CarrierServer.HOST, 9), Ct);

		string received = await StreamReading.ReadTextToEndAsync(forward.Stream, TimeSpan.FromSeconds(20), Ct);

		Assert.Empty(received);
		Assert.True(transport.IsAlive);
	}

	/// <summary>Verifies that a read that waits when the server drops the connection fails as a connection failure, for a command and for a forward.</summary>
	/// <param name="kind">The kind of the channel.</param>
	[Theory]
	[InlineData(DeviceChannelKind.Command)]
	[InlineData(DeviceChannelKind.Forward)]
	[SuppressMessage("Reliability", "CA2022:Avoid inexact read", Justification = "The read is expected to fail.")]
	public async Task PendingRead_WhenTheServerDropsTheConnection_IsAConnectionFailure(DeviceChannelKind kind)
	{
		using LoopbackTarget target = new(echo: false);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		DeviceChannelRequest request = kind == DeviceChannelKind.Command ? DeviceChannelRequest.ForCommand("cat") : DeviceChannelRequest.ForForward(CarrierServer.HOST, target.Port);
		await using IDeviceChannel channel = await channels.OpenAsync(request, Ct);
		Assert.True(await StreamReading.PollAsync(() => target.Accepted == (kind == DeviceChannelKind.Forward ? 1 : 0), TimeSpan.FromSeconds(10), Ct), "The forward did not reach its target.");
		Task<int> pending = channel.Stream.ReadAsync(new byte[16], Ct).AsTask();

		_ = server.DisconnectAll();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await pending.WaitAsync(TimeSpan.FromSeconds(20), Ct));
	}

	/// <summary>Verifies that a channel that its owner disposed ends its stream without blaming the connection, which is still up.</summary>
	/// <param name="command">The command: one that ended and one that still runs.</param>
	[Theory]
	[InlineData("echo done")]
	[InlineData("cat")]
	[SuppressMessage("Reliability", "CA2022:Avoid inexact read", Justification = "The end of the stream is what the test asks for.")]
	public async Task Read_OfADisposedChannel_EndsWithoutAConnectionFailure(string command)
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		IDeviceChannel channel = await channels.OpenAsync(DeviceChannelRequest.ForCommand(command), Ct);
		await channel.DisposeAsync();

		byte[] buffer = new byte[64];
		while (await channel.Stream.ReadAsync(buffer, Ct) > 0)
		{
		}

		Assert.True(transport.IsAlive);
	}

	/// <summary>Verifies that the provider of a connection that was closed refuses a channel as a connection failure.</summary>
	[Fact]
	public async Task Open_AfterTheConnectionWasClosed_IsAConnectionFailure()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		IDeviceChannelProvider channels = await ProvideAsync(transport);
		await transport.DisposeAsync();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channels.OpenAsync(DeviceChannelRequest.ForCommand("echo late"), Ct));
	}

	private static async Task<IDeviceChannelProvider> ProvideAsync(IDeviceTransport transport) =>
		Assert.IsType<IDeviceChannelProvider>(await new SshDeviceChannelCapabilityProvider().TryProvideAsync(new ContractCapabilityContext(transport), Ct), exactMatch: false);

	// A channel whose streams have ended and that answers how it ended with a given failure.
	private sealed class EndedChannel(Exception failure) : ISshChannel
	{
		public SshChannelKind Kind => SshChannelKind.Exec;

		public Stream Stream { get; } = new MemoryStream();

		public Stream? ErrorStream => null;

		public ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default) => ValueTask.FromException<SshChannelExit>(failure);

		public ValueTask DisposeAsync() => Stream.DisposeAsync();
	}

	private sealed class ForeignTransport : IDeviceTransport
	{
		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
