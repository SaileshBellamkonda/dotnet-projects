// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>A client made from the protocol library alone, one step at a time.</summary>
internal sealed class ClientPeer : IAsyncDisposable
{
	public const string USER = "tester";

	private readonly ServiceProvider _provider;
	private SshTransport? _transport;
	private SshConnection? _connection;

	private ClientPeer(Action<ISshBuilder>? configure)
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
	public static async Task<ClientPeer> HandshakeAsync(
		ISshCarrier carrier,
		CancellationToken cancellationToken,
		Action<ISshBuilder>? configure = null,
		ISshHostKeyVerifier? verifier = null)
	{
		ClientPeer peer = new(configure);
		SshClientTransportOptions options = new()
		{
			Registry = peer._provider.GetRequiredService<ISshRegistry>(),
			HostName = "server.example",
			HostKeyVerifier = verifier ?? new TrustingVerifier(),
		};
		peer._transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken);
		await peer.Transport.RequestServiceAsync("ssh-userauth", cancellationToken);

		return peer;
	}

	/// <summary>Logs in with a password and starts the connection layer.</summary>
	public static async Task<ClientPeer> LoginAsync(
		ISshCarrier carrier,
		CancellationToken cancellationToken,
		string user = USER,
		SshLimits? limits = null)
	{
		ClientPeer peer = await HandshakeAsync(carrier, cancellationToken);

		if (!await peer.TryPasswordAsync(user, ServerHost.PASSWORD, cancellationToken))
		{
			throw new InvalidOperationException("The server refused the password.");
		}

		peer.StartConnection(user, limits);

		return peer;
	}

	public ReadOnlyMemory<byte> SessionId => Transport.SessionId;

	/// <summary>Sends one authentication request and returns the answer, with banners skipped.</summary>
	public async Task<SshMessage> AuthenticateAsync(string user, string method, byte[] fields, CancellationToken cancellationToken)
	{
		await SendRequestAsync(user, method, fields, cancellationToken);

		return await ReceiveAsync(cancellationToken);
	}

	/// <summary>Sends one authentication request and does not wait for the answer.</summary>
	public async Task SendRequestAsync(
		string user,
		string method,
		byte[] fields,
		CancellationToken cancellationToken,
		string service = Requests.SERVICE)
	{
		SshAuthenticationRequest request = new()
		{
			UserName = user,
			ServiceName = service,
			MethodName = method,
			MethodFields = fields,
		};
		await Transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken);
	}

	public Task<SshMessage> PublicKeyAsync(string user, TestKey key, CancellationToken cancellationToken) =>
		AuthenticateAsync(user, "publickey", Requests.PublicKey(SessionId, user, key), cancellationToken);

	public Task<SshMessage> PasswordAsync(string user, string password, CancellationToken cancellationToken) =>
		AuthenticateAsync(user, "password", Requests.Password(password), cancellationToken);

	public async Task<SshMessage> ReceiveAsync(CancellationToken cancellationToken)
	{
		SshMessage message = await Transport.ReceiveAsync(cancellationToken);

		while (message.Number == SshMessageNumbers.USERAUTH_BANNER)
		{
			message = await Transport.ReceiveAsync(cancellationToken);
		}

		return message;
	}

	public async Task<bool> TryPasswordAsync(string user, string password, CancellationToken cancellationToken)
	{
		byte[] fields = new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray();
		SshMessage answer = await AuthenticateAsync(user, "password", fields, cancellationToken);

		return answer.Number == SshMessageNumbers.USERAUTH_SUCCESS;
	}

	public void StartConnection(string user = USER, SshLimits? limits = null) =>
		_connection = SshConnection.Start(Transport, new SshConnectionOptions { UserName = user, Limits = limits ?? new SshLimits() });

	/// <summary>Opens a session channel and asks for <paramref name="command"/> on it.</summary>
	public async Task<ISshChannel> StartCommandAsync(string command, CancellationToken cancellationToken)
	{
		ISshChannel channel = await Connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return await channel.SendRequestAsync(SshSessionRequests.Command(command), cancellationToken)
			? channel
			: throw new InvalidOperationException("The server refused the command.");
	}

	/// <summary>Runs a command to its end and returns what it wrote.</summary>
	public async Task<string> RunAsync(string command, CancellationToken cancellationToken)
	{
		await using ISshChannel channel = await StartCommandAsync(command, cancellationToken);
		using StreamReader reader = new(channel.Stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

		return await reader.ReadToEndAsync(cancellationToken);
	}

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

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
