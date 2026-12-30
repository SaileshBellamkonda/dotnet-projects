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
	public const string ENTRY_SOURCE = "test-store:1";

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

	/// <summary>Gets what sets up what a connection of this server serves.</summary>
	public Action<SshConnectionOptions>? ConfigureConnection { get; init; }

	/// <summary>Gets what this server identifies itself with; the library's own where <see langword="null"/>.</summary>
	public SshIdentification? Identification { get; init; }

	/// <summary>Gets the method name of every authentication request that arrived.</summary>
	public ConcurrentQueue<string> AuthenticationRequests { get; } = new();

	/// <summary>Makes a known-hosts entry, by default the one that trusts this server.</summary>
	public SshKnownHost Entry(string hostName = HOST, int port = 22, SshKnownHostKind kind = SshKnownHostKind.Trusted, SshPublicKey? key = null) =>
		new() { HostName = hostName, Port = port, Kind = kind, Key = key ?? HostKey, Source = ENTRY_SOURCE };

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
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey], Identification = Identification };
		SshTransport transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken);
		_accepted.Add(transport);

		return transport;
	}

	/// <summary>Serves the next connect up to a running connection, for the test user's password.</summary>
	public Task<SshConnection> AcceptAsync(CancellationToken cancellationToken) => AcceptAsync(AnswerPassword, cancellationToken);

	/// <summary>Serves the next connect, answering every authentication message as the script says.</summary>
	/// <param name="answer">
	/// Gives the answers to a message: to the request, or to <see langword="null"/> for a method message.
	/// </param>
	/// <param name="cancellationToken">Cancels the serving.</param>
	/// <returns>A task that returns the connection once an answer was SUCCESS.</returns>
	public async Task<SshConnection> AcceptAsync(Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> answer, CancellationToken cancellationToken)
	{
		InMemoryCarrier carrier = await Connector.AcceptAsync(cancellationToken);

		return await ServeAsync(carrier, answer, cancellationToken);
	}

	/// <summary>Serves a connect that arrived on the carrier, answering as <see cref="AcceptAsync(Func{SshAuthenticationRequest?, IReadOnlyList{SshMessage}}, CancellationToken)"/> does.</summary>
	public async Task<SshConnection> ServeAsync(ISshCarrier carrier, Func<SshAuthenticationRequest?, IReadOnlyList<SshMessage>> answer, CancellationToken cancellationToken)
	{
		SshTransport transport = await AcceptTransportAsync(carrier, cancellationToken);
		await transport.AcceptServiceAsync(cancellationToken);
		bool accepted = false;

		while (!accepted)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);
			SshAuthenticationRequest? request = message.Number == AuthenticationWire.REQUEST ? SshAuthenticationMessages.ParseRequest(message) : null;

			if (request is not null)
			{
				AuthenticationRequests.Enqueue(request.MethodName);
			}

			foreach (SshMessage reply in answer(request))
			{
				accepted |= reply.Number == AuthenticationWire.SUCCESS_NUMBER;
				await transport.SendAsync(reply, cancellationToken);
			}
		}

		SshConnectionOptions options = new() { UserName = USER };
		ConfigureConnection?.Invoke(options);
		SshConnection connection = SshConnection.Start(transport, options);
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

	/// <summary>Answers as a server that accepts the test user's password.</summary>
	public static IReadOnlyList<SshMessage> AnswerPassword(SshAuthenticationRequest? request) =>
		request is { MethodName: "password" } && IsPassword(request.MethodFields)
			? [SshAuthenticationMessages.Success()]
			: [SshAuthenticationMessages.Failure(["password"], partialSuccess: false)];

	private static bool IsPassword(ReadOnlyMemory<byte> fields)
	{
		PeerDataReader reader = new(fields);

		return !reader.ReadBoolean() && reader.ReadText() == PASSWORD;
	}
}
