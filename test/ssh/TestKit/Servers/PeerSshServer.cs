// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.TestKit.Servers;

/// <summary>
/// A server made from the protocol library alone: it takes one password and then does only what its handlers say, so
/// that a test chooses what a client is sent. It can also be the client's end of a connection, for code that needs a
/// connection and no client library.
/// </summary>
public sealed class PeerSshServer : IAsyncDisposable
{
	/// <summary>The host name the server is known by.</summary>
	public const string HOST = "server.example";

	/// <summary>The user the password belongs to.</summary>
	public const string USER = "tester";

	/// <summary>The password that is accepted.</summary>
	public const string PASSWORD = "correct-horse";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ConcurrentBag<IAsyncDisposable> _opened = [];

	/// <summary>Initializes a new instance of the <see cref="PeerSshServer"/> class with a new host key.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public PeerSshServer()
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the handlers of channel opens; add to it before a connection starts.</summary>
	/// <value>Empty at first.</value>
	public IList<ISshChannelHandler> ChannelHandlers { get; } = [];

	/// <summary>Gets the handlers of channel requests; add to it before a connection starts.</summary>
	/// <value>Empty at first.</value>
	public IList<ISshChannelRequestHandler> ChannelRequestHandlers { get; } = [];

	/// <summary>Gets the handlers of global requests; add to it before a connection starts.</summary>
	/// <value>Empty at first.</value>
	public IList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; } = [];

	/// <summary>Gets or sets the limits of the server's end of each connection.</summary>
	/// <value>The defaults.</value>
	public SshLimits Limits { get; set; } = new();

	/// <summary>Gets or sets the password this server accepts.</summary>
	/// <value><see cref="PASSWORD"/> at first.</value>
	public string AcceptedPassword { get; set; } = PASSWORD;

	/// <summary>Gets every password that was offered, accepted or not, in the order they arrived.</summary>
	/// <value>Empty at first.</value>
	public ConcurrentQueue<string> Passwords { get; } = new();

	/// <summary>Gets the public host key of the server.</summary>
	/// <value>A new key for each instance.</value>
	public SshPublicKey HostKey => _hostKey.PublicKey;

	/// <summary>Makes the client's options of the key exchange with this server.</summary>
	/// <param name="verifier">The judge of the host key; <see langword="null"/> trusts every key.</param>
	/// <returns>The options.</returns>
	public SshClientTransportOptions ClientOptions(ISshHostKeyVerifier? verifier = null) => new()
	{
		Registry = _provider.GetRequiredService<ISshRegistry>(),
		HostName = HOST,
		HostKeyVerifier = verifier ?? new TrustingVerifier(),
	};

	/// <summary>Serves a carrier up to a running connection.</summary>
	/// <param name="carrier">The server's end of the carrier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the server's end of the connection.</returns>
	public async Task<SshConnection> AcceptAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] };
		SshTransport transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		_opened.Add(transport);
		await transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false);
		bool accepted = false;

		while (!accepted)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
			accepted = request.MethodName == "password" && IsPassword(request.MethodFields);
			SshMessage answer = accepted ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.Failure(["password"], partialSuccess: false);
			await transport.SendAsync(answer, cancellationToken).ConfigureAwait(false);
		}

		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = USER,
			Limits = Limits,
			ChannelHandlers = [.. ChannelHandlers],
			ChannelRequestHandlers = [.. ChannelRequestHandlers],
			GlobalRequestHandlers = [.. GlobalRequestHandlers],
		});
		_opened.Add(connection);

		return connection;
	}

	/// <summary>Connects a client, made from the protocol library alone, to this server over two carrier ends.</summary>
	/// <param name="clientEnd">The client's end of the carrier.</param>
	/// <param name="serverEnd">The server's end of the carrier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns both ends of the connection.</returns>
	public async Task<(SshConnection Client, SshConnection Server)> ConnectAsync(ISshCarrier clientEnd, ISshCarrier serverEnd, CancellationToken cancellationToken = default)
	{
		Task<SshConnection> server = AcceptAsync(serverEnd, cancellationToken);
		SshTransport transport = await SshTransport.ConnectAsync(clientEnd, ClientOptions(), cancellationToken).ConfigureAwait(false);
		_opened.Add(transport);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken).ConfigureAwait(false);
		SshAuthenticationRequest request = new()
		{
			UserName = USER,
			ServiceName = "ssh-connection",
			MethodName = "password",
			MethodFields = new PeerDataWriter().WriteBoolean(false).WriteString(AcceptedPassword).ToArray(),
		};
		await transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken).ConfigureAwait(false);
		SshAuthenticationMessages.ParseSuccess(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
		SshConnection client = SshConnection.Start(transport, new SshConnectionOptions { UserName = USER });
		_opened.Add(client);

		return (client, await server.ConfigureAwait(false));
	}

	/// <summary>Connects a client to this server over in-memory carriers.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns both ends of the connection.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transports own the carriers.")]
	public Task<(SshConnection Client, SshConnection Server)> CreatePairAsync(CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();

		return ConnectAsync(client, server, cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable item in _opened)
		{
			await item.DisposeAsync().ConfigureAwait(false);
		}

		_hostKey.Dispose();
		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	private bool IsPassword(ReadOnlyMemory<byte> fields)
	{
		PeerDataReader reader = new(fields);
		bool change = reader.ReadBoolean();
		string offered = reader.ReadText();
		Passwords.Enqueue(offered);

		return !change && offered == AcceptedPassword;
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
