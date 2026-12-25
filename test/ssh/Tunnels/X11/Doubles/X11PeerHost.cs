// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Tunnels.X11.Doubles;

/// <summary>
/// A server made from the protocol library: it has sessions, records each <c>x11-req</c> and opens <c>x11</c> channels
/// when a test asks it to.
/// </summary>
internal sealed class X11PeerHost : IAsyncDisposable
{
	private readonly PeerSshServer _server = new() { Limits = new SshLimits { MaximumChannels = 200 } };

	public X11PeerHost()
	{
		_server.ChannelHandlers.Add(new SessionHandler());
		_server.ChannelRequestHandlers.Add(new RequestRecorder("x11-req", this));
		_server.ChannelRequestHandlers.Add(new ShellHandler());
	}

	public InMemoryCarrierConnector Connector { get; } = new();

	/// <summary>Gets the data of every <c>x11-req</c>.</summary>
	public ConcurrentQueue<ReadOnlyMemory<byte>> Requests { get; } = new();

	/// <summary>Gets or sets whether an <c>x11-req</c> succeeds.</summary>
	public bool Accepts { get; set; } = true;

	/// <summary>Connects a client and returns both ends.</summary>
	public async Task<(ISshConnection Client, ISshConnection Server)> ConnectAsync(X11Client client, CancellationToken cancellationToken)
	{
		Task<SshConnection> server = AcceptAsync(cancellationToken);
		ISshConnection connection = await client.ConnectAsync(cancellationToken);

		return (connection, await server);
	}

	/// <summary>Opens an <c>x11</c> channel as a server does when a program connects to the forwarded display.</summary>
	public static Task<ISshChannel> OpenX11Async(ISshConnection server, CancellationToken cancellationToken) =>
		server.OpenChannelAsync(
			"x11",
			new SshChannelOptions { Data = new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(40000).ToArray() },
			cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _server.DisposeAsync();

	private async Task<SshConnection> AcceptAsync(CancellationToken cancellationToken) =>
		await _server.AcceptAsync(await Connector.AcceptAsync(cancellationToken), cancellationToken);

	private sealed class SessionHandler : ISshChannelHandler
	{
		public string ChannelType => "session";

		// The channel is closed when the handler returns, so the handler stays as long as the session is open.
		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}
	}

	private sealed class RequestRecorder(string name, X11PeerHost host) : ISshChannelRequestHandler
	{
		public string ChannelType => "session";

		public string RequestName => name;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			host.Requests.Enqueue(request.Data.ToArray());

			return ValueTask.FromResult(host.Accepts);
		}
	}

	private sealed class ShellHandler : ISshChannelRequestHandler
	{
		public string ChannelType => "session";

		public string RequestName => "shell";

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);
	}
}
