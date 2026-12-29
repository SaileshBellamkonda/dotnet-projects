// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Broker;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.PublicKeys;
using GoldBull.Ssh.TestKit;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The protocols that run inside a session or beside it: the public key subsystem (RFC 4819) as its server and its client
/// read it, and the connection broker's as a client reads it.
/// </summary>
public sealed class SubsystemFuzzTests
{
	[Fact]
	public async Task PublicKeyRequests()
	{
		byte[] add = Packet(
			"add",
			(ref writer) =>
			{
				writer.WriteString(Seeds.Ecdsa.PublicKey.KeyType);
				writer.WriteString(Seeds.Ecdsa.PublicKey.Blob.Span);
				writer.WriteBoolean(true);
				writer.WriteUInt32(1);
				writer.WriteString("comment");
				writer.WriteString("a key");
				writer.WriteBoolean(false);
			});
		byte[] remove = Packet(
			"remove",
			(ref writer) =>
			{
				writer.WriteString(Seeds.Ecdsa.PublicKey.KeyType);
				writer.WriteString(Seeds.Ecdsa.PublicKey.Blob.Span);
			});
		List<byte[]> seeds = [add, remove, Packet("list", static (ref _) => { }), Packet("listattributes", static (ref _) => { })];

		foreach (int version in new[] { 2, 3 })
		{
			await Fuzzer.RunAsync(seeds, input => _ = SshPublicKeyRequest.Parse(input, version, 32), 20_000, typeof(SshException));
		}

		SshPublicKeySubsystemOptions options = new();
		SshPublicKeyGates gates = new();

		// The session as a whole, from the version the client asks for to its requests.
		await Fuzzer.RunAsync(
			[
				Seeds.Join(
					Framed(Packet("version", static (ref writer) => writer.WriteUInt32(3))),
					Framed(add),
					Framed(Packet("list", static (ref _) => { })),
					Framed(remove)),
			],
			async (input, token) =>
			{
				SshPublicKeyServerSession session = new("alice", 3, options, new Keys(), Seeds.Registry, gates, logger: null);
				await using Duplex client = new(input);
				await session.RunAsync(client, token);
			},
			10_000,
			typeof(SshException),
			typeof(IOException));
	}

	[Fact]
	public async Task PublicKeyReplies()
	{
		byte[] seed = Seeds.Join(
			Framed(Packet("version", static (ref writer) => writer.WriteUInt32(3))),
			Framed(Packet(
				"publickey",
				(ref writer) =>
				{
					writer.WriteString(Seeds.Ecdsa.PublicKey.KeyType);
					writer.WriteString(Seeds.Ecdsa.PublicKey.Blob.Span);
					writer.WriteUInt32(1);
					writer.WriteString("comment");
					writer.WriteString("a key");
				})),
			Framed(Packet(
				"status",
				static (ref writer) =>
				{
					writer.WriteUInt32(0);
					writer.WriteString("done");
					writer.WriteString("en");
				})));

		await Fuzzer.RunAsync(
			[seed],
			static async (input, token) =>
			{
				await using PeerSshServer server = new();
				server.ChannelHandlers.Add(new Session());
				server.ChannelRequestHandlers.Add(new Subsystem(input));
				(SshConnection connection, _) = await server.CreatePairAsync(token);
				await using SshPublicKeyClient client = await SshPublicKeyClient.OpenAsync(connection, cancellationToken: token);
				_ = await client.ListAsync(cancellationToken: token);
			},
			1_000,
			typeof(SshException),
			typeof(IOException));
	}

	[Fact]
	public Task BrokerFraming() => Fuzzer.RunAsync(
		[Seeds.Join(SshBrokerProtocol.Window(1, 100), SshBrokerProtocol.Data(1, 0, Seeds.Utf8("data")))],
		static async (input, token) =>
		{
			SshBrokerReader reader = new(new MemoryStream(input), TimeProvider.System, ReadOnlyMemory<byte>.Empty);

			while (await reader.ReadAsync(token) is not null)
			{
			}
		},
		20_000,
		typeof(InvalidDataException));

	[Fact]
	public Task BrokerMessagesToAClient() => Fuzzer.RunAsync(
		[
			Seeds.Join(
				Frame(SshBrokerProtocol.OPENED, static (ref writer) =>
				{
					writer.WriteUInt32(1);
					writer.WriteUInt32(1);
				}),
				SshBrokerProtocol.Window(1, 100),
				SshBrokerProtocol.Data(1, 0, Seeds.Utf8("data")),
				SshBrokerProtocol.Request(1, "exit-status", wantReply: false, new byte[] { 0, 0, 0, 0 }),
				SshBrokerProtocol.Frame(SshBrokerProtocol.EOF, 1),
				SshBrokerProtocol.Frame(SshBrokerProtocol.CLOSE, 1),
				SshBrokerProtocol.Frame(SshBrokerProtocol.DISCONNECTED, 11)),
		],
		static async (input, token) =>
		{
			Duplex broker = new(input);
			SshBrokerReader reader = new(broker, TimeProvider.System, ReadOnlyMemory<byte>.Empty);
			SshNegotiatedAlgorithms algorithms = new()
			{
				KeyExchange = "curve25519-sha256",
				HostKey = "ecdsa-sha2-nistp256",
				CipherClientToServer = "aes256-gcm@openssh.com",
				CipherServerToClient = "aes256-gcm@openssh.com",
				CompressionClientToServer = "none",
				CompressionServerToClient = "none",
			};
			await using SshBrokerConnection connection = new(broker, reader, 1, "alice", algorithms);
			await connection.Closed.WaitAsync(token);
		},
		10_000);

	// Length, version, type and fields, as the protocol frames a message.
	private static byte[] Frame(byte type, Seeds.Writing fields)
	{
		byte[] body = Seeds.Join([SshBrokerProtocol.VERSION, type], Seeds.Fields(fields));

		return Seeds.Fields((ref writer) => writer.WriteString(body));
	}

	// Name and fields (RFC 4819 section 3).
	private static byte[] Packet(string name, Seeds.Writing fields) =>
		Seeds.Join(Seeds.Fields((ref writer) => writer.WriteString(name)), Seeds.Fields(fields));

	private static byte[] Framed(byte[] packet) => Seeds.Fields((ref writer) => writer.WriteString(packet));

	private sealed class Session : ISshChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}
	}

	// Takes the subsystem and says the input in place of one.
	private sealed class Subsystem(byte[] said) : ISshChannelRequestHandler
	{
		public string ChannelType => "session";

		public string RequestName => "subsystem";

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			await channel.Stream.WriteAsync(said, cancellationToken);
			await channel.CompleteWritesAsync(cancellationToken);

			return true;
		}
	}

	private sealed class Keys : ISshAuthorizedKeyStore
	{
		private readonly List<SshAuthorizedKey> _keys = [];

		public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>([.. _keys]);

		public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default)
		{
			_keys.Add(key);

			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(_keys.RemoveAll(key => key.Key.Blob.Span.SequenceEqual(publicKey.Blob.Span)) > 0);
	}
}
