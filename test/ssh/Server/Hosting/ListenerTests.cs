// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ListenerTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ListenerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SERVER-001")]
	public async Task Accept_ClientRunsACommand_HandlerSeesUserAddressAndSession()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		IPEndPoint from = new(IPAddress.Parse("192.0.2.10"), 50000);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(from), Token);

		string output = await client.RunAsync("uptime", Token);

		Assert.Equal("uptime", output);
		TestCommands.Program program = Assert.Single(host.Commands.Started);
		Assert.Equal(ClientPeer.USER, program.Session.User.UserName);
		Assert.Equal(from, program.Session.User.RemoteEndPoint);
		Assert.Equal(client.Connection.SessionId.ToArray(), program.Session.Channel.Connection.SessionId.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SERVER-002")]
	public async Task Accept_BadPeers_AreDroppedAndTheNextClientIsServed()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, timeProvider: time);

		await using InMemoryCarrier garbage = host.Listener.Connect();
		await garbage.Stream.WriteAsync("GET / HTTP/1.0\r\n\r\n"u8.ToArray(), Token);
		await Waiting.AdvanceUntilAsync(time, Waiting.UntilDroppedAsync(garbage, Token), TimeSpan.FromSeconds(31), Token);

		await using InMemoryCarrier gone = host.Listener.Connect();
		gone.Abort();

		await using InMemoryCarrier stalled = host.Listener.Connect();
		await Waiting.AdvanceUntilAsync(time, Waiting.UntilDroppedAsync(stalled, Token), TimeSpan.FromSeconds(31), Token);

		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		Assert.Equal("ok", await client.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-003")]
	public async Task Accept_Throws_ListenerKeepsAcceptingAndLogsTheFault()
	{
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log);

		host.Listener.Fail(new IOException("accept-fault-marker"));

		await using ClientPeer first = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ClientPeer second = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		Assert.Equal("first", await first.RunAsync("first", Token));
		Assert.Equal("second", await second.RunAsync("second", Token));
		// The fault is named by its type; its message is whatever the thrower put there, and stays out of the log.
		Assert.Contains(log.Entries, entry => entry.Message.Contains(typeof(IOException).FullName!, StringComparison.Ordinal));
		Assert.DoesNotContain(log.Entries, entry => entry.Everything.Contains("accept-fault-marker", StringComparison.Ordinal));
	}

	// The address is asked for after the stop has been checked for, so the stop passes while it is being asked.
	[Fact]
	[Trait("Case", "TC-SERVER-004")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end, and the client's is disposed.")]
	public async Task Stop_WhileACarrierIsBeingAdmitted_DoesNotLeaveItServed()
	{
		using ManualResetEventSlim release = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier held = client;
		SlowCarrier slow = new(server, release);
		host.Listener.Hand(slow);
		await slow.Asked.WaitAsync(Token);

		await host.StopServicesAsync(new CancellationToken(canceled: true));
		release.Set();

		Assert.Equal(string.Empty, await Waiting.UntilDroppedAsync(client, Token));
		Assert.Empty(host.Connections.List());
	}

	[Fact]
	[Trait("Case", "TC-SERVER-024")]
	public async Task Start_WithAConsumerListener_BindsNoSocket()
	{
		using TcpListener occupied = new(IPAddress.Loopback, 0);
		occupied.Start();
		int port = ((IPEndPoint)occupied.LocalEndpoint).Port;

		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder => builder.UpdateListenOptions(ServerHost.OWNER, listen =>
		{
			listen.Addresses.Add("127.0.0.1");
			listen.Port = port;
		}));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		Assert.Equal("ok", await client.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-028")]
	public async Task ListenAsync_BuiltInListener_AcceptsTcpUntilDisposed()
	{
		SshServerListenOptions options = new() { Port = 0 };
		options.Addresses.Add("127.0.0.1");
		SshTcpServerListenerFactory factory = new(options);
		ISshServerListener listener = await factory.ListenAsync(Token);
		IPEndPoint bound = Assert.IsType<IPEndPoint>(listener.LocalEndPoint);
		Assert.NotEqual(0, bound.Port);

		// A client of both families would report its IPv4 address in the IPv6 form, which no IPv4 listener can see.
		using TcpClient client = new(AddressFamily.InterNetwork);
		await client.ConnectAsync(bound, Token);
		await using (ISshCarrier carrier = await listener.AcceptAsync(Token))
		{
			await client.GetStream().WriteAsync("hello"u8.ToArray(), Token);
			byte[] received = new byte[5];
			await carrier.Stream.ReadExactlyAsync(received, Token);

			Assert.Equal("hello"u8.ToArray(), received);
			Assert.Equal(client.Client.LocalEndPoint, carrier.RemoteEndPoint);
			Assert.Equal(bound, carrier.LocalEndPoint);
		}

		await listener.DisposeAsync();
		await Assert.ThrowsAsync<ObjectDisposedException>(() => listener.AcceptAsync(Token).AsTask());

		options.Port = 70000;
		await Assert.ThrowsAnyAsync<ArgumentException>(() => factory.ListenAsync(Token).AsTask());
	}

	private sealed class SlowCarrier(ISshCarrier inner, ManualResetEventSlim release) : ISshCarrier
	{
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Asked => _asked.Task;

		public Stream Stream => inner.Stream;

		public EndPoint? RemoteEndPoint
		{
			get
			{
				_asked.TrySetResult();
				_ = release.Wait(TimeSpan.FromSeconds(30));

				return inner.RemoteEndPoint;
			}
		}

		public EndPoint? LocalEndPoint => inner.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}
}
