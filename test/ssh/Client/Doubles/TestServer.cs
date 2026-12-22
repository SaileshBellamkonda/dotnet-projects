// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// A server for client tests, made from the protocol library alone: a transport, password authentication message by
/// message, and the connection protocol.
/// </summary>
internal sealed class TestServer : IAsyncDisposable
{
	public const string HOST = "server.example";
	public const string USER = "tester";
	public const string PASSWORD = "correct-horse";
	public const string KNOWN_HOSTS_LINE = "known_hosts:1";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ConcurrentBag<IAsyncDisposable> _accepted = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public TestServer(Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}

		_provider = services.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; } = new();

	public SshPublicKey HostKey => _hostKey.PublicKey;

	/// <summary>Gets the method name of every authentication request that arrived.</summary>
	public ConcurrentQueue<string> AuthenticationRequests { get; } = new();

	/// <summary>Makes a known-hosts entry, by default the one that trusts this server.</summary>
	public SshKnownHost Entry(string hostName = HOST, int port = 22, SshKnownHostKind kind = SshKnownHostKind.Trusted, SshPublicKey? key = null) =>
		new() { HostName = hostName, Port = port, Kind = kind, Key = key ?? HostKey, Source = KNOWN_HOSTS_LINE };

	/// <summary>Gets a key of the host key's type that is not the host key.</summary>
	public SshPublicKey OtherKey()
	{
		byte[] blob = HostKey.Blob.ToArray();
		blob[^1] ^= 1;

		return new SshPublicKey { KeyType = HostKey.KeyType, Blob = blob };
	}

	/// <summary>Runs the key exchange on the next carrier.</summary>
	public async Task<SshTransport> AcceptTransportAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] };
		SshTransport transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken);
		_accepted.Add(transport);

		return transport;
	}

	/// <summary>Serves the next connect up to a running connection.</summary>
	public async Task<SshConnection> AcceptAsync(CancellationToken cancellationToken)
	{
		InMemoryCarrier carrier = await Connector.AcceptAsync(cancellationToken);
		SshTransport transport = await AcceptTransportAsync(carrier, cancellationToken);
		await transport.AcceptServiceAsync(cancellationToken);
		bool accepted = false;

		while (!accepted)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken));
			AuthenticationRequests.Enqueue(request.MethodName);
			accepted = request.MethodName == "password" && IsPassword(request.MethodFields);
			await transport.SendAsync(accepted ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.Failure(["password"], partialSuccess: false), cancellationToken);
		}

		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions { UserName = USER });
		_accepted.Add(connection);

		return connection;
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

	private static bool IsPassword(ReadOnlyMemory<byte> fields)
	{
		PeerDataReader reader = new(fields);

		return !reader.ReadBoolean() && reader.ReadText() == PASSWORD;
	}
}
