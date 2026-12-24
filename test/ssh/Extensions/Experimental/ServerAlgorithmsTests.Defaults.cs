// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.BouncyCastleAlgorithms;
using GoldBull.Ssh.Extensions.Experimental.Doubles;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>What the draft and optional packages leave alone when they are referenced or added.</summary>
public sealed partial class ServerAlgorithmsTests
{
	[Fact]
	[Trait("Case", "TC-EXT-027")]
	public void ChaCha20Poly1305_IsInNoFirstPartyPackage()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(algorithms => algorithms
			.AddLegacyAlgorithms(Ends.OWNER)
			.AddCertificates(Ends.OWNER)
			.AddMlDsa(Ends.OWNER)
			.AddCompositeSignatures(Ends.OWNER)
			.AddPureMlKem(Ends.OWNER)
			.AddCipher(Ends.OWNER, SshAesGcmCipher.Aes128)
			.AddCipher(Ends.OWNER, SshAesGcmCipher.Aes256));
		using ServiceProvider provider = services.BuildServiceProvider();

		IReadOnlyList<string> ciphers = provider.GetRequiredService<ISshRegistry>().Ciphers.Names;

		Assert.Contains("aes256-ctr", ciphers);
		Assert.DoesNotContain(ciphers, name => name.StartsWith("chacha20-poly1305", StringComparison.Ordinal));
	}

	// The draft registers chacha20-poly1305 as identical to the deployed private name, and peers have either.
	[Theory]
	[InlineData("chacha20-poly1305")]
	[InlineData("chacha20-poly1305@openssh.com")]
	[Trait("Case", "TC-EXT-044")]
	public async Task SampleChaCha20Poly1305_CarriesASessionUnderEitherName(string name)
	{
		void Add(ISshBuilder builder) => builder.ConfigureAlgorithms(algorithms => algorithms
			.AddBouncyCastleAlgorithms()
			.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => [name]));
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey], Add, Token);
		await using LibraryClient client = new(new QueueConnector(_listener), Add);

		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);

		Assert.False(reply.Succeeded);
		Assert.Equal(name, connection.Algorithms.CipherClientToServer);
		Assert.Equal(name, connection.Algorithms.CipherServerToClient);
	}

	[Fact]
	[Trait("Case", "TC-EXT-028")]
	public async Task PluggedInTwoKeyCipher_GetsBothKeysAndNoMac()
	{
		TwoKeyCipher cipher = new();
		void Add(ISshBuilder builder) => builder.ConfigureAlgorithms(algorithms => algorithms
			.AddCipher(Ends.OWNER, cipher)
			.UpdateAlgorithmOrder(Ends.OWNER, SshAlgorithmCategory.Cipher, _ => [TwoKeyCipher.NAME]));
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey], Add, Token);
		await using LibraryClient client = new(new QueueConnector(_listener), Add);

		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);

		Assert.False(reply.Succeeded);
		Assert.Equal(TwoKeyCipher.NAME, connection.Algorithms.CipherClientToServer);
		Assert.Null(connection.Algorithms.MacClientToServer);
		Assert.Null(connection.Algorithms.MacServerToClient);
		Assert.All(cipher.Keys, key => Assert.Equal(64, key.Length));
		Assert.Equal(2, cipher.Keys.Select(Convert.ToHexString).Distinct().Count());
	}

	[Fact]
	[Trait("Case", "TC-EXT-030")]
	public async Task ReferencedButNotTurnedOn_ChangesNothingOnTheWire()
	{
		string[] drafts = [CLIENT_INDICATOR, SERVER_INDICATOR, "mlkem512-sha256", "mlkem768-sha256", "mlkem1024-sha384"];
		TappedCarrier? clientSide = null;
		TappedCarrier? serverSide = null;
		QueueConnector connector = new(_listener) { Wrap = carrier => clientSide = new TappedCarrier(carrier) };
		// The first connection is watched; the second one of this test goes to the server as it is.
		_listener.Wrap = carrier => serverSide is null ? serverSide = new TappedCarrier(carrier) : carrier;
		await using LibraryServer server = await LibraryServer.StartAsync(_listener, [_hostKey], null, Token);
		await using LibraryClient client = new(connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		(SshRawSession raw, ChannelReader<SshRequest> advertised) = await SshRawSession.ConnectAsync(_listener, Token);
		await using SshRawSession session = raw;
		await session.Connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);

		Assert.All([Seen.Parse(clientSide!.CopySeen()), Seen.Parse(serverSide!.CopySeen())], seen =>
		{
			Assert.DoesNotContain("C=", seen.Line, StringComparison.Ordinal);
			Assert.DoesNotContain("R=", seen.Line, StringComparison.Ordinal);
			Assert.Empty(seen.Offer.KeyExchangeAlgorithms.Intersect(drafts));
			Assert.DoesNotContain(seen.Offer.ServerHostKeyAlgorithms, name => name.Contains("mldsa", StringComparison.Ordinal));
		});
		Assert.False(advertised.TryRead(out _));
		Assert.DoesNotContain("publickey-kem", session.Methods);
		Assert.Contains("password", session.Methods);
	}
}

/// <summary>A connection made from the protocol library, which records host key advertisements.</summary>
internal sealed class SshRawSession : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshTransport _transport;

	private SshRawSession(ServiceProvider provider, SshTransport transport, SshConnection connection, IReadOnlyList<string> methods)
	{
		_provider = provider;
		_transport = transport;
		Connection = connection;
		Methods = methods;
	}

	public SshConnection Connection { get; }

	/// <summary>Gets the methods the server named when it refused <c>none</c>.</summary>
	public IReadOnlyList<string> Methods { get; }

	public static async Task<(SshRawSession Session, ChannelReader<SshRequest> Advertised)> ConnectAsync(
		QueueListener listener,
		CancellationToken cancellationToken,
		Action<ISshBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		configure?.Invoke(builder);
		ServiceProvider provider = services.BuildServiceProvider();
		SshClientTransportOptions options = new()
		{
			Registry = provider.GetRequiredService<ISshRegistry>(),
			HostName = Ends.HOST,
			HostKeyVerifier = new TrustingVerifier(),
		};
		SshTransport transport = await SshTransport.ConnectAsync(listener.Connect(), options, cancellationToken).ConfigureAwait(false);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken).ConfigureAwait(false);
		await transport.SendAsync(Request("none", []), cancellationToken).ConfigureAwait(false);
		SshAuthenticationFailure refused = SshAuthenticationMessages.ParseFailure(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
		await transport.SendAsync(Request("password", new PeerDataWriter().WriteBoolean(false).WriteString(Ends.PASSWORD).ToArray()), cancellationToken).ConfigureAwait(false);
		SshAuthenticationMessages.ParseSuccess(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
		Channel<SshRequest> seen = Channel.CreateUnbounded<SshRequest>();
		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = Ends.USER,
			GlobalRequestHandlers = [new Recorder("hostkeys", seen.Writer), new Recorder("hostkeys-00@openssh.com", seen.Writer)],
		});

		return (new SshRawSession(provider, transport, connection, refused.Methods), seen.Reader);
	}

	public async ValueTask DisposeAsync()
	{
		await Connection.DisposeAsync().ConfigureAwait(false);
		await _transport.DisposeAsync().ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	private static SshMessage Request(string method, byte[] fields) => SshAuthenticationMessages.Request(new SshAuthenticationRequest
	{
		UserName = Ends.USER,
		ServiceName = "ssh-connection",
		MethodName = method,
		MethodFields = fields,
	});

	private sealed class Recorder(string name, ChannelWriter<SshRequest> seen) : ISshGlobalRequestHandler
	{
		public string RequestName => name;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			seen.TryWrite(request with { Data = request.Data.ToArray() });

			return ValueTask.FromResult(new SshRequestReply(false, default));
		}
	}
}
