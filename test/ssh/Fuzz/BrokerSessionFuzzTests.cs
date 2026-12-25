// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

using GoldBull.Ssh.Broker;
using GoldBull.Ssh.Client;
using GoldBull.Ssh.TestKit;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The broker's end of its protocol: what a client of the local endpoint sends, mutated, with a target that resolves to
/// a real connection, so that channels open and carry data. Whatever arrives, the session of that client ends.
/// </summary>
public sealed class BrokerSessionFuzzTests
{
	[Fact]
	public async Task MessagesFromAClient()
	{
		// How many inputs connected to the server, to show that the messages get past the first one.
		StrongBox<int> connected = new();

		await Fuzzer.RunAsync(
			Sequences(),
			async (input, token) =>
			{
				await using Server server = new(connected);
				await using SshBrokerSharedConnections connections = new(server, TimeSpan.FromSeconds(1), TimeProvider.System);
				SshBrokerServices services = new()
				{
					Targets = new Targets(),
					Check = new Owner(),
					Connections = connections,
					Audit = new SshBrokerAudit(null, TimeProvider.System, null),
					Clock = TimeProvider.System,
					ChannelShare = 16 * 1024,
					Stopping = token,
				};
				Dialogue client = new(input);
				await using SshBrokerSession session = new(services, client);
				await session.RunAsync();
			},
			500);

		Assert.NotEqual(0, connected.Value);
	}

	private static List<byte[]> Sequences()
	{
		byte[] connect = Message(SshBrokerProtocol.CONNECT, static (ref writer) =>
		{
			writer.WriteUInt32(1);
			writer.WriteString("host.example");
			writer.WriteUInt32(22);
			writer.WriteString("alice");
			writer.WriteString("");
			writer.WriteString("");
		});
		byte[] open = Message(SshBrokerProtocol.OPEN, static (ref writer) =>
		{
			writer.WriteUInt32(2);
			writer.WriteUInt32(1);
			writer.WriteString("session");
			writer.WriteString("");
		});
		byte[] request = Message(SshBrokerProtocol.REQUEST, static (ref writer) =>
		{
			writer.WriteUInt32(1);
			writer.WriteString("exec");
			writer.WriteBoolean(true);
			writer.WriteString(Seeds.Fields(static (ref inner) => inner.WriteString("uptime")));
		});
		byte[] data = Message(SshBrokerProtocol.DATA, static (ref writer) =>
		{
			writer.WriteUInt32(1);
			writer.WriteUInt32(0);
			writer.WriteString("input");
		});
		byte[] window = Message(SshBrokerProtocol.WINDOW, static (ref writer) =>
		{
			writer.WriteUInt32(1);
			writer.WriteUInt32(100);
		});

		return
		[
			connect,
			Seeds.Join(connect, open, request, data, window, OfChannel(SshBrokerProtocol.EOF), OfChannel(SshBrokerProtocol.CLOSE)),
		];

		static byte[] OfChannel(byte type) => Message(type, static (ref writer) => writer.WriteUInt32(1));
	}

	private static byte[] Message(byte type, Seeds.Writing fields)
	{
		byte[] body = Seeds.Join([SshBrokerProtocol.VERSION, type], Seeds.Fields(fields));

		return Seeds.Fields((ref writer) => writer.WriteString(body));
	}

	// Says one message at a time and then waits a moment for an answer, as a client does: what follows a CONNECT names
	// the connection the answer gave.
	private sealed class Dialogue(byte[] said) : Stream
	{
		private readonly SemaphoreSlim _answered = new(0);
		private int _at;
		private int _frameEnd;
		private bool _connecting;

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_at == _frameEnd)
			{
				if (_at > 0)
				{
					// A CONNECT is answered once a connection stands; most other messages are not answered at all.
					await _answered.WaitAsync(_connecting ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromMilliseconds(5), cancellationToken);
				}

				int left = said.Length - _at;
				uint length = left >= 4 ? BinaryPrimitives.ReadUInt32BigEndian(said.AsSpan(_at)) : 0;
				_frameEnd = _at + (left >= 4 && length <= left - 4 ? 4 + (int)length : left);
				_connecting = _frameEnd - _at > 5 && said[_at + 5] == SshBrokerProtocol.CONNECT;
			}

			int count = Math.Min(buffer.Length, _frameEnd - _at);
			said.AsMemory(_at, count).CopyTo(buffer);
			_at += count;

			return count;
		}

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			_answered.Release();

			return ValueTask.CompletedTask;
		}

		public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The broker reads asynchronously.");

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The broker writes asynchronously.");

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_answered.Dispose();
			}

			base.Dispose(disposing);
		}
	}

	private sealed class Targets : ISshBrokerTargetResolver
	{
		public ValueTask<SshConnectionIdentity?> ResolveAsync(SshBrokerTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshConnectionIdentity?>(new SshConnectionIdentity
			{
				HostName = PeerSshServer.HOST,
				UserName = PeerSshServer.USER,

				// The broker refuses an identity without its own credentials and host keys; the peer asks for neither.
				Credentials = new SshCredentialSet { Methods = [] },
				HostTrust = new SshHostTrust { Verifier = new Owner() },
			});
	}

	private sealed class Owner : ISshBrokerIdentityCheck, ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });

		public ValueTask<SshBrokerPeer> CheckClientAsync(Stream connection, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshBrokerPeer { IsCurrentUser = true });

		public ValueTask<bool> CheckBrokerAsync(Stream connection, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

		public ValueTask<bool> IsOwnEndpointAsync(string endpoint, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);
	}

	private sealed class Server(StrongBox<int> connected) : ISshClient, IAsyncDisposable
	{
		private readonly PeerSshServer _server = new();

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes both ends.")]
		public async ValueTask<ISshConnection> ConnectAsync(SshConnectionIdentity identity, CancellationToken cancellationToken = default)
		{
			(ISshConnection client, _) = await _server.CreatePairAsync(cancellationToken);
			Interlocked.Increment(ref connected.Value);

			return client;
		}

		public ValueTask DisposeAsync() => _server.DisposeAsync();
	}
}
