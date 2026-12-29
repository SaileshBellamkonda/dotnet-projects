// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Interop.OpenSsh;
using GoldBull.Ssh.Protocol.Transport;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>The client library as it connects to the OpenSSH server of <see cref="OpenSshServerFixture"/>.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class OurClient : IAsyncDisposable
{
	private readonly OpenSshServerFixture _server;
	private readonly ServiceProvider _provider;

	/// <summary>Builds a client that trusts the keys of the server and no other.</summary>
	/// <param name="server">The server.</param>
	/// <param name="configure">What a test changes.</param>
	/// <param name="trusted">The host keys it trusts instead of those of the server.</param>
	public OurClient(OpenSshServerFixture server, Action<ISshClientBuilder>? configure = null, IReadOnlyList<SshPublicKey>? trusted = null)
	{
		_server = server;
		HostKeys = new PinnedHostKeys(trusted ?? server.HostKeys);
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureAlgorithms(InteropAlgorithms.AddAll);
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(InteropAlgorithms.OWNER, new Tap(Carriers)));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets what was asked about the host key, once for every key exchange.</summary>
	public PinnedHostKeys HostKeys { get; }

	/// <summary>Gets the connections to the server, which keep the bytes it sent.</summary>
	public ConcurrentQueue<TappedCarrier> Carriers { get; } = new();

	/// <summary>Gets the client itself, for the extensions that take one.</summary>
	public ISshClient Client => _provider.GetRequiredService<ISshClient>();

	/// <summary>Connects and logs in.</summary>
	/// <param name="containerPort">The port inside the container.</param>
	/// <param name="cancellationToken">A token that cancels the attempt.</param>
	/// <param name="methods">The methods to log in with; the ECDSA key of the user when there is none.</param>
	/// <returns>The connection.</returns>
	public async Task<ISshConnection> ConnectAsync(
		ushort containerPort,
		CancellationToken cancellationToken,
		params ISshClientAuthenticationMethod[] methods) =>
		await Client.ConnectAsync(Identity(_server.HostName, _server.PublishedPort(containerPort), methods), cancellationToken);

	/// <summary>Describes a server to connect to, with the pinned host keys.</summary>
	/// <param name="host">The host.</param>
	/// <param name="port">The port.</param>
	/// <param name="methods">The methods to log in with; the ECDSA key of the user when there is none.</param>
	/// <returns>The identity.</returns>
	public SshConnectionIdentity Identity(string host, int port, params ISshClientAuthenticationMethod[] methods) => new()
	{
		HostName = host,
		Port = port,
		UserName = OpenSshServerFixture.USER_NAME,
		HostTrust = new SshHostTrust { Verifier = HostKeys },
		Credentials = new SshCredentialSet
		{
			Methods = methods.Length > 0 ? methods : [new SshPublicKeyAuthenticationMethod(_server.UserKey)],
		},
	};

	/// <summary>Runs a command on a new session channel and reads all it writes.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="command">The command line.</param>
	/// <param name="input">What the command reads.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>The standard output, the standard error and how the command ended.</returns>
	public static async Task<(byte[] Output, string Error, SshSessionExit Exit)> RunAsync(
		ISshConnection connection,
		string command,
		ReadOnlyMemory<byte> input,
		CancellationToken cancellationToken)
	{
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, cancellationToken);

		return await RunOnAsync(channel, command, input, cancellationToken);
	}

	/// <summary>Runs a command on an open session channel and reads all it writes.</summary>
	/// <param name="channel">The channel, which the run closes.</param>
	/// <param name="command">The command line.</param>
	/// <param name="input">What the command reads.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>The standard output, the standard error and how the command ended.</returns>
	public static async Task<(byte[] Output, string Error, SshSessionExit Exit)> RunOnAsync(
		ISshChannel channel,
		string command,
		ReadOnlyMemory<byte> input,
		CancellationToken cancellationToken)
	{
		await using ISshRemoteProgram program = await new SshSessionClient().StartCommandAsync(channel, command, cancellationToken: cancellationToken);
		Task<byte[]> output = ReadToEndAsync(channel.Stream, cancellationToken);
		Task<byte[]> error = ReadToEndAsync(channel.GetExtendedDataStream(1), cancellationToken);

		if (!input.IsEmpty)
		{
			await channel.Stream.WriteAsync(input, cancellationToken);
		}

		await channel.CompleteWritesAsync(cancellationToken);
		SshSessionExit exit = await program.Completion.WaitAsync(cancellationToken);

		return (await output, Encoding.UTF8.GetString(await error), exit);
	}

	/// <summary>Sends random bytes through <c>cat</c> and asserts that they come back unchanged.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="length">The number of bytes.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>A task that completes when the bytes are compared.</returns>
	public static async Task AssertEchoesAsync(ISshConnection connection, int length, CancellationToken cancellationToken)
	{
		byte[] data = RandomNumberGenerator.GetBytes(length);

		(byte[] output, string error, SshSessionExit exit) = await RunAsync(connection, "cat", data, cancellationToken);

		Assert.Equal(string.Empty, error);
		Assert.Equal(0u, exit.ExitStatus);
		Assert.Equal(data.Length, output.Length);
		Assert.True(data.AsSpan().SequenceEqual(output), "The bytes came back changed.");
	}

	/// <summary>Reads a stream to its end.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="cancellationToken">A token that cancels the read.</param>
	/// <returns>All it held.</returns>
	public static async Task<byte[]> ReadToEndAsync(Stream stream, CancellationToken cancellationToken)
	{
		using MemoryStream all = new();
		await stream.CopyToAsync(all, cancellationToken);

		return all.ToArray();
	}

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	/// <summary>Trusts a host key when its blob is one of the pinned ones (RFC 4251 section 4.1).</summary>
	internal sealed class PinnedHostKeys(IReadOnlyList<SshPublicKey> pinned) : ISshHostKeyVerifier
	{
		/// <summary>Gets the questions, in order.</summary>
		public ConcurrentQueue<SshHostKeyContext> Asked { get; } = new();

		/// <summary>Gets the number of key exchanges after the first one.</summary>
		public int ReExchanges => Asked.Count(static context => context.IsReExchange);

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Asked.Enqueue(context);
			bool trusted = pinned.Any(key => key.Blob.Span.SequenceEqual(context.HostKey.Blob.Span));

			return ValueTask.FromResult(new SshHostKeyVerification { Decision = trusted ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Unknown });
		}
	}

	private sealed class Tap(ConcurrentQueue<TappedCarrier> carriers) : ISshCarrierConnector
	{
		private readonly SshTcpCarrierConnector _tcp = new();

		public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			TappedCarrier carrier = new(await _tcp.ConnectAsync(target, cancellationToken));
			carriers.Enqueue(carrier);

			return carrier;
		}
	}
}
