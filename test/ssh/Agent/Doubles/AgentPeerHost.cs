// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// A server made from the protocol library. It accepts the test password and the public keys a test names, records
/// what it is asked, and opens agent channels when a test asks it to (RFC 9987 section 7).
/// </summary>
internal sealed class AgentPeerHost : IAsyncDisposable
{
	public const string STANDARD_REQUEST = "agent-req";
	public const string STANDARD_CHANNEL = "agent-connect";
	public const string VENDOR_REQUEST = "auth-agent-req@openssh.com";
	public const string VENDOR_CHANNEL = "auth-agent@openssh.com";

	// SSH_MSG_USERAUTH_PK_OK (RFC 4252 section 7).
	private const byte PUBLIC_KEY_OK = 60;

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly bool _advertises;
	private readonly ConcurrentBag<IAsyncDisposable> _opened = [];

	/// <summary>Initializes a new instance of the <see cref="AgentPeerHost"/> class.</summary>
	/// <param name="advertises">Whether it announces the standard names in EXT_INFO.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public AgentPeerHost(bool advertises = false)
	{
		_advertises = advertises;
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; } = new();

	/// <summary>Gets the names of the channel requests, in the order they arrived.</summary>
	public ConcurrentQueue<string> Requests { get; } = new();

	/// <summary>Gets the public key blobs that are accepted.</summary>
	public List<byte[]> AcceptedKeys { get; } = [];

	/// <summary>Gets the public key blob of every signed request.</summary>
	public ConcurrentQueue<byte[]> SignedWith { get; } = new();

	/// <summary>Connects a client and returns both ends.</summary>
	public async Task<(ISshConnection Client, ISshConnection Server)> ConnectAsync(
		AgentSshClient client,
		CancellationToken cancellationToken,
		ISshClientAuthenticationMethod? method = null)
	{
		Task<SshConnection> server = AcceptAsync(cancellationToken);
		ISshConnection connection = await client.ConnectAsync(cancellationToken, method);

		return (connection, await server);
	}

	/// <summary>Opens an agent channel as a server does when a program reaches for the agent.</summary>
	public static Task<ISshChannel> OpenAsync(ISshConnection server, string channelType, CancellationToken cancellationToken) =>
		server.OpenChannelAsync(channelType, options: null, cancellationToken).AsTask();

	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable item in _opened)
		{
			await item.DisposeAsync();
		}

		_hostKey.Dispose();
		await _provider.DisposeAsync();
	}

	private async Task<SshConnection> AcceptAsync(CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new()
		{
			Registry = _provider.GetRequiredService<ISshRegistry>(),
			HostKeys = [_hostKey],
			Extensions = _advertises ? [new AgentForwardAnnouncement()] : [],
		};
		SshTransport transport = await SshTransport.AcceptAsync(await Connector.AcceptAsync(cancellationToken), options, cancellationToken);
		_opened.Add(transport);
		await transport.AcceptServiceAsync(cancellationToken);

		while (!await AnswerAsync(transport, cancellationToken))
		{
		}

		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = PeerSshServer.USER,
			ChannelHandlers = [new SessionHandler()],
			ChannelRequestHandlers =
			[
				new Recorder(STANDARD_REQUEST, Requests),
				new Recorder(VENDOR_REQUEST, Requests),
				new Recorder("exec", Requests),
			],
		});
		_opened.Add(connection);

		return connection;
	}

	// Signatures are not checked: the tests are about which key the client asks an agent to sign with.
	private async Task<bool> AnswerAsync(SshTransport transport, CancellationToken cancellationToken)
	{
		SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken));
		bool accepted = false;

		if (request.MethodName == "password")
		{
			accepted = true;
		}
		else if (request.MethodName == "publickey")
		{
			PeerDataReader fields = new(request.MethodFields);
			bool signed = fields.ReadBoolean();
			ReadOnlyMemory<byte> algorithm = fields.ReadString();
			byte[] blob = fields.ReadString().ToArray();

			if (signed)
			{
				SignedWith.Enqueue(blob);
			}

			if (AcceptedKeys.Any(key => key.SequenceEqual(blob)))
			{
				if (!signed)
				{
					byte[] body = new PeerDataWriter().WriteString(algorithm.Span).WriteString(blob).ToArray();
					await transport.SendAsync(new SshMessage(PUBLIC_KEY_OK, body), cancellationToken);

					return false;
				}

				accepted = true;
			}
		}

		SshMessage answer = accepted ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.Failure(["publickey", "password"], partialSuccess: false);
		await transport.SendAsync(answer, cancellationToken);

		return accepted;
	}

	private sealed class AgentForwardAnnouncement : ISshExtension
	{
		public string Name => "agent-forward";

		public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "0"u8.ToArray();
	}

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

	private sealed class Recorder(string name, ConcurrentQueue<string> requests) : ISshChannelRequestHandler
	{
		public string ChannelType => "session";

		public string RequestName => name;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			requests.Enqueue(name);

			return ValueTask.FromResult(true);
		}
	}
}
