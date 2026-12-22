// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>
/// A server double made from the protocol library alone: it takes one password and then does only what its handlers say,
/// so that a test chooses what a client is sent.
/// </summary>
internal sealed class PeerHost : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly string _password;
	private readonly ConcurrentBag<IAsyncDisposable> _accepted = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public PeerHost(string hostName = ForwardingClient.HOST, string password = ForwardingClient.PASSWORD)
	{
		HostName = hostName;
		_password = password;
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
	}

	public string HostName { get; }

	public InMemoryCarrierConnector Connector { get; } = new();

	/// <summary>Gets the handlers of channel opens; add to it before the client connects.</summary>
	public List<ISshChannelHandler> ChannelHandlers { get; } = [];

	/// <summary>Gets the handlers of global requests; add to it before the client connects.</summary>
	public List<ISshGlobalRequestHandler> RequestHandlers { get; } = [];

	/// <summary>Gets every password that was offered.</summary>
	public ConcurrentQueue<string> Passwords { get; } = new();

	/// <summary>Serves the next connect up to a running connection.</summary>
	public async Task<SshConnection> AcceptAsync(CancellationToken cancellationToken)
	{
		InMemoryCarrier carrier = await Connector.AcceptAsync(cancellationToken);
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] };
		SshTransport transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken);
		_accepted.Add(transport);
		await transport.AcceptServiceAsync(cancellationToken);
		bool accepted = false;

		while (!accepted)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken));
			accepted = request.MethodName == "password" && IsPassword(request.MethodFields);
			await transport.SendAsync(accepted ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.Failure(["password"], partialSuccess: false), cancellationToken);
		}

		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = ForwardingClient.USER,
			ChannelHandlers = ChannelHandlers,
			GlobalRequestHandlers = RequestHandlers,
		});
		_accepted.Add(connection);

		return connection;
	}

	/// <summary>Connects a client to this server and gives both ends of the connection.</summary>
	public async Task<(ISshConnection Client, SshConnection Server)> ConnectAsync(ForwardingClient client, CancellationToken cancellationToken)
	{
		Task<SshConnection> accepted = AcceptAsync(cancellationToken);
		ISshConnection connection = await client.ConnectAsync(cancellationToken);
		_accepted.Add(connection);

		return (connection, await accepted);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable item in _accepted)
		{
			await item.DisposeAsync();
		}

		_hostKey.Dispose();
		await _provider.DisposeAsync();
	}

	private bool IsPassword(ReadOnlyMemory<byte> fields)
	{
		PeerDataReader reader = new(fields);
		bool change = reader.ReadBoolean();
		string offered = reader.ReadText();
		Passwords.Enqueue(offered);

		return !change && offered == _password;
	}
}
