// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Server.Separation.UserProcess;
using GoldBull.Ssh.TestKit.InMemory;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The listener of a forwarded display in the process of an account, after its session let it go.</summary>
/// <remarks>Specification: RFC 4254 section 6.3; GoldBull design for the port that stays bound.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserDisplayTests
{
	// Programs still have the display in their environment, so nobody else may get its port while the login lives.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-203")]
	public async Task Unlisten_OfADisplay_KeepsThePortAndClosesWhatComes()
	{
		await using Login login = new();
		int port = await login.ListenAsync(1);
		string folder = Path.GetDirectoryName(await login.AuthorizeAsync(2, of: 1))!;

		login.Unlisten(1);
		await UntilAsync(() => !Directory.Exists(folder));

		using (Socket program = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
		{
			await program.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
			Assert.Equal(0, await ReadToCloseAsync(program));
		}

		Assert.False(TryBind(port));
		await login.EndAsync();
		Assert.True(TryBind(port));
	}

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-204")]
	public async Task Unlisten_OfAnotherListener_FreesThePort()
	{
		await using Login login = new();
		int port = await login.ListenAsync(1);

		login.Unlisten(1);
		await UntilAsync(() => TryBind(port));
	}

	// Each display holds a port until the login ends, so their number is bounded.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-205")]
	public async Task Authority_BeyondTheDisplaysOfALogin_IsRefused()
	{
		await using Login login = new();
		uint id = 0;

		for (int i = 0; i < SshUserForwarding.MAXIMUM_DISPLAYS; i++)
		{
			uint listener = ++id;
			_ = await login.ListenAsync(listener);
			_ = await login.AuthorizeAsync(++id, listener);
			login.Unlisten(listener);
		}

		uint last = ++id;
		_ = await login.ListenAsync(last);

		Assert.Null(await login.TryAuthorizeAsync(++id, last));
	}

	// The programs of the login run until they are ended, after everything else stopped: the port is theirs until then.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-207")]
	public async Task Stop_KeepsTheDisplayPortUntilDisposal()
	{
		await using Login login = new();
		int port = await login.ListenAsync(1);
		_ = await login.AuthorizeAsync(2, of: 1);

		await login.StopAsync();

		using (Socket program = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
		{
			await program.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
			Assert.Equal(0, await ReadToCloseAsync(program));
		}

		Assert.False(TryBind(port));
		await login.EndAsync();
		Assert.True(TryBind(port));
	}

	// An accept that fails once, as for a connection reset while it waited, must not give the port away.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-208")]
	public async Task HeldPort_AfterAFailedAccept_IsStillHeld()
	{
		Loopback factory = new();
		await using Login login = new(factory);
		int port = await login.ListenAsync(1);
		string folder = Path.GetDirectoryName(await login.AuthorizeAsync(2, of: 1))!;
		factory.FailNextAccept();

		login.Unlisten(1);
		await UntilAsync(() => !Directory.Exists(folder));

		using Socket program = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await program.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
		Assert.Equal(0, await ReadToCloseAsync(program));
		Assert.False(TryBind(port));
	}

	// A check of the peer that fails lets nothing through: the next connection is waited for.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-209")]
	public async Task Accept_WhenThePeerCheckThrows_CarriesNothingOfThatConnection()
	{
		int checks = 0;
		await using Login login = new(isOwn: (_, _) => Interlocked.Increment(ref checks) == 1
			? throw new InvalidOperationException("The table cannot be read.")
			: true);
		int port = await login.ListenAsync(1);
		_ = await login.AuthorizeAsync(2, of: 1);
		Task<bool> accepted = login.AcceptAsync(3, from: 1);

		using Socket unchecked_ = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await unchecked_.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
		Assert.Equal(0, await ReadToCloseAsync(unchecked_));
		Assert.False(accepted.IsCompleted);

		using Socket checkedOne = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await checkedOne.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
		Assert.True(await accepted);
	}

	// Whether another socket gets the port. It does not ask for it exclusively, which Windows would refuse while a
	// connection the listener closed still lingers.
	private static bool TryBind(int port)
	{
		using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

		try
		{
			socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
			socket.Listen();

			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}

	private static async Task<int> ReadToCloseAsync(Socket socket)
	{
		try
		{
			return await socket.ReceiveAsync(new byte[1], TestContext.Current.CancellationToken)
				.AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
		}
		catch (SocketException)
		{
			return 0;
		}
	}

	private static async Task UntilAsync(Func<bool> condition)
	{
		for (int i = 0; i < 600 && !condition(); i++)
		{
			await Task.Delay(50, TestContext.Current.CancellationToken);
		}

		Assert.True(condition());
	}

	// The server's end of the link to a process of an account.
	private sealed class Login : IAsyncDisposable
	{
		private readonly InMemoryCarrier _near;
		private readonly InMemoryCarrier _far;
		private readonly SshUserLink _server;
		private readonly SshUserLink _process;
		private readonly ServiceProvider _services;
		private readonly SshUserForwarding _forwarding;
		// Stands for xauth where the system runs it; it writes what it is told to the file it is given.
		private readonly string _xauth = Path.Combine(Path.GetTempPath(), "xauth" + Path.GetRandomFileName());
		private bool _ended;

		public Login(Loopback? factory = null, Func<SshForwardingEndpoint?, SshForwardingEndpoint, bool>? isOwn = null)
		{
			(_near, _far) = InMemoryCarrier.CreatePair();
			_server = new SshUserLink(_near.Stream);
			_process = new SshUserLink(_far.Stream);
			_services = new ServiceCollection().AddSingleton<ISshForwardingListenerFactory>(factory ?? new Loopback()).BuildServiceProvider();
			_forwarding = new SshUserForwarding(_services, name: null, _process, isOwn ?? (static (_, _) => true));

			if (!OperatingSystem.IsWindows())
			{
				File.WriteAllText(_xauth, "#!/bin/sh\ncat > \"$3\"\n");
				File.SetUnixFileMode(_xauth, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}
		}

		public async Task<int> ListenAsync(uint id)
		{
			Take(SshUserFrame.Listen, id, static writer =>
			{
				writer.Write("x11");
				writer.Write("127.0.0.1");
				writer.Write(0);
			});
			(bool done, _, int port) = await AnswerAsync(id);
			Assert.True(done);

			return port;
		}

		public async Task<string> AuthorizeAsync(uint id, uint of) =>
			await TryAuthorizeAsync(id, of) ?? throw new InvalidOperationException("No authority file was written.");

		public async Task<string?> TryAuthorizeAsync(uint id, uint of)
		{
			Take(SshUserFrame.Authority, id, writer =>
			{
				writer.Write(of);
				writer.Write(OperatingSystem.IsWindows() ? "" : _xauth);
				writer.Write("MIT-MAGIC-COOKIE-1");
				writer.Write("00112233445566778899aabbccddeeff");
				writer.Write(1);
				writer.Write("127.0.0.1:10");
			});
			(bool done, string path, _) = await AnswerAsync(id);

			return done ? path : null;
		}

		public async Task<bool> AcceptAsync(uint id, uint from)
		{
			Take(SshUserFrame.Accept, id, writer => writer.Write(from));

			return (await AnswerAsync(id)).Done;
		}

		public Task StopAsync() => _forwarding.StopAsync();

		public void Unlisten(uint id) => Take(SshUserFrame.Unlisten, id, static _ => { });

		public async Task EndAsync()
		{
			if (!_ended)
			{
				_ended = true;
				await _forwarding.DisposeAsync();
			}
		}

		public async ValueTask DisposeAsync()
		{
			await EndAsync();
			_server.Dispose();
			_process.Dispose();
			await _services.DisposeAsync();
			await _near.DisposeAsync();
			await _far.DisposeAsync();
			File.Delete(_xauth);
		}

		private void Take(SshUserFrame kind, uint id, Action<BinaryWriter> fields)
		{
			using MemoryStream buffer = new();

			using (BinaryWriter writer = new(buffer, Encoding.UTF8, leaveOpen: true))
			{
				fields(writer);
			}

			Assert.True(_forwarding.Take(kind, id, buffer.ToArray()));
		}

		private async Task<(bool Done, string Address, int Port)> AnswerAsync(uint id)
		{
			(SshUserFrame kind, uint of, byte[] fields) = (await _server.ReadAsync(TestContext.Current.CancellationToken)
				.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))!.Value;
			Assert.Equal((SshUserFrame.Opened, id), (kind, of));
			using BinaryReader reader = new(new MemoryStream(fields));

			return (reader.ReadBoolean(), reader.ReadString(), reader.ReadInt32());
		}
	}

	// A listener on a free port of the loopback address, held as the listener of a display holds its own.
	private sealed class Loopback : ISshForwardingListenerFactory
	{
		private int _failures;

		public string ProtocolName => "x11";

		public void FailNextAccept() => Volatile.Write(ref _failures, 1);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener that is returned owns the socket.")]
		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

			if (OperatingSystem.IsWindows())
			{
				socket.ExclusiveAddressUse = true;
			}

			socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
			socket.Listen();

			return ValueTask.FromResult<ISshForwardingListener>(new Listener(socket, this));
		}

		private sealed class Listener(Socket socket, Loopback factory) : ISshForwardingListener
		{
			public SshForwardingEndpoint Binding { get; } = new("127.0.0.1", ((IPEndPoint)socket.LocalEndPoint!).Port);

			public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
			{
				if (Interlocked.Exchange(ref factory._failures, 0) == 1)
				{
					throw new SocketException((int)SocketError.ConnectionReset);
				}

				return new Connection(await socket.AcceptAsync(cancellationToken));
			}

			public ValueTask DisposeAsync()
			{
				socket.Dispose();

				return ValueTask.CompletedTask;
			}
		}

		private sealed class Connection(Socket socket) : ISshForwardedConnection
		{
			public Stream Stream { get; } = new NetworkStream(socket, ownsSocket: true);

			public SshForwardingEndpoint? Originator => null;

			public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask DisposeAsync() => Stream.DisposeAsync();
		}
	}
}
