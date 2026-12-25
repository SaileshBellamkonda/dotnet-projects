// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>A client made from the protocol library alone, one step at a time.</summary>
internal sealed class PolicyPeer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private SshTransport? _transport;
	private SshConnection? _connection;

	private PolicyPeer(Action<ISshBuilder>? configure)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public SshTransport Transport => _transport ?? throw new InvalidOperationException("There is no transport.");

	public SshConnection Connection => _connection ?? throw new InvalidOperationException("There is no connection.");

	/// <summary>Runs the key exchange and asks for the authentication service.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the peer.")]
	public static async Task<PolicyPeer> HandshakeAsync(ISshCarrier carrier, CancellationToken cancellationToken, Action<ISshBuilder>? configure = null, SshLimits? limits = null, Action<ISshRegistry>? registered = null)
	{
		PolicyPeer peer = new(configure);
		ISshRegistry registry = peer._provider.GetRequiredService<ISshRegistry>();
		registered?.Invoke(registry);
		SshClientTransportOptions options = new()
		{
			Registry = registry,
			HostName = "server.example",
			HostKeyVerifier = new TrustingVerifier(),
			Limits = limits ?? new SshLimits(),
		};
		peer._transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken);
		await peer.Transport.RequestServiceAsync("ssh-userauth", cancellationToken);

		return peer;
	}

	/// <summary>Logs in with the right password and starts the connection layer.</summary>
	public static async Task<PolicyPeer> LoginAsync(ISshCarrier carrier, CancellationToken cancellationToken, string user = PolicyServer.USER)
	{
		PolicyPeer peer = await HandshakeAsync(carrier, cancellationToken);

		if (await peer.PasswordAsync(user, PolicyServer.PASSWORD, cancellationToken) != SshMessageNumbers.USERAUTH_SUCCESS)
		{
			throw new InvalidOperationException("The server refused the password.");
		}

		peer.StartConnection(user);

		return peer;
	}

	public void StartConnection(string user = PolicyServer.USER) =>
		_connection = SshConnection.Start(Transport, new SshConnectionOptions { UserName = user, Limits = new SshLimits() });

	/// <summary>Logs in with the right password and leaves the transport to the test.</summary>
	public static async Task<PolicyPeer> AuthenticatedAsync(ISshCarrier carrier, CancellationToken cancellationToken, Action<ISshBuilder>? configure = null)
	{
		PolicyPeer peer = await HandshakeAsync(carrier, cancellationToken, configure);
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, cancellationToken));

		return peer;
	}

	/// <summary>Sends a password and returns the number of the answer.</summary>
	public Task<byte> PasswordAsync(string user, string password, CancellationToken cancellationToken) =>
		AuthenticateAsync(user, "password", new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(), cancellationToken);

	/// <summary>Sends a signed <c>publickey</c> request and returns the number of the answer.</summary>
	public Task<byte> PublicKeyAsync(string user, UserKey key, CancellationToken cancellationToken) =>
		AuthenticateAsync(user, "publickey", key.SignedRequest(Transport.SessionId, user), cancellationToken);

	/// <summary>Asks whether a key would be accepted and returns the number of the answer.</summary>
	public Task<byte> QueryAsync(string user, UserKey key, CancellationToken cancellationToken) =>
		AuthenticateAsync(user, "publickey", key.Query(), cancellationToken);

	/// <summary>Opens a session channel and sends <paramref name="request"/> on it.</summary>
	public async Task<(ISshChannel Channel, bool Accepted)> SessionAsync(SshRequest request, CancellationToken cancellationToken)
	{
		ISshChannel channel = await Connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return (channel, await channel.SendRequestAsync(request, cancellationToken));
	}

	/// <summary>Sends a global request and returns whether the server succeeded it.</summary>
	public async Task<bool> GlobalAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
		(await Connection.SendGlobalRequestAsync(new SshRequest(name, data, WantReply: true), cancellationToken)).Succeeded;

	/// <summary>Opens a <c>direct-tcpip</c> channel to a target.</summary>
	public ValueTask<ISshChannel> DirectAsync(string host, int port, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> data = new PeerDataWriter()
			.WriteString(host)
			.WriteUInt32((uint)port)
			.WriteString("192.0.2.7")
			.WriteUInt32(40000)
			.ToArray();

		return Connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = data }, cancellationToken);
	}

	/// <summary>Asks for a remote forwarding on an address.</summary>
	public Task<bool> ListenAsync(string address, CancellationToken cancellationToken) =>
		GlobalAsync("tcpip-forward", new PeerDataWriter().WriteString(address).WriteUInt32(0).ToArray(), cancellationToken);

	/// <summary>Opens an SFTP client on this connection.</summary>
	public ValueTask<ISshSftpClient> SftpAsync(CancellationToken cancellationToken) =>
		new SshSftpClientFactory(new SshSftpClientOptions { Enabled = true }).OpenAsync(Connection, cancellationToken);

	public async ValueTask DisposeAsync()
	{
		if (_connection is not null)
		{
			await _connection.DisposeAsync();
		}

		if (_transport is not null)
		{
			await _transport.DisposeAsync();
		}

		await _provider.DisposeAsync();
	}

	private async Task<byte> AuthenticateAsync(string user, string method, byte[] fields, CancellationToken cancellationToken)
	{
		SshAuthenticationRequest request = new()
		{
			UserName = user,
			ServiceName = "ssh-connection",
			MethodName = method,
			MethodFields = fields,
		};
		await Transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken);
		SshMessage answer = await Transport.ReceiveAsync(cancellationToken);

		while (answer.Number == SshMessageNumbers.USERAUTH_BANNER)
		{
			answer = await Transport.ReceiveAsync(cancellationToken);
		}

		return answer.Number;
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
