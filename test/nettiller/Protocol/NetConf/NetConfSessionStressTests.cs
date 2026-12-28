// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Ten users of one device with a server that misbehaves and callers that give up. Afterwards no stream is left open, no session holds a lock (RFC 6241 section 7.5 releases it with the session), every slot of the device is free
/// and no task of the server is left running.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A stress test needs a repeatable sequence, not a secret one.")]
public sealed class NetConfSessionStressTests
{
	private const int USERS = 10;

	private const int ROUNDS = 12;

	private static readonly NetConfServerFault[] _faults =
	[
		NetConfServerFault.CloseMidReply, NetConfServerFault.OversizedReply, NetConfServerFault.WrongMessageId, NetConfServerFault.MissingMessageId, NetConfServerFault.DuplicateReply,
		NetConfServerFault.UnsolicitedReply, NetConfServerFault.AnotherSessionReply, NetConfServerFault.EveryErrorTag, NetConfServerFault.WarningOnly, NetConfServerFault.NoReply, NetConfServerFault.ByteByByte,
	];

	[Theory]
	[InlineData(11)]
	[InlineData(23)]
	[InlineData(47)]
	public async Task RandomFaultsAndCancellation_LeaveNothingBehind(int seed)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bound.CancelAfter(TimeSpan.FromMinutes(2));
		await using Connector connector = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector);
		_ = services.Configure<EndpointPoolOptions>(static pools => pools.Capacity[NetConfOptions.PROTOCOL_KEY] = USERS);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(static options =>
		{
			options.RequestTimeout = TimeSpan.FromMilliseconds(500);
			options.MaxMessageBytes = 64 * 1024;
		});
		connector.Server.OversizedReplyBytes = 128 * 1024;

		await using (ServiceProvider provider = services.BuildServiceProvider())
		{
			INetConfClient client = provider.GetRequiredService<INetConfClient>();
			await Task.WhenAll(Enumerable.Range(0, USERS).Select(user => UseAsync(client, connector.Server, new Random((seed * 100) + user), bound.Token))).WaitAsync(bound.Token);

			// A fault that no reply used is taken by this session, so that the check of the slots has a quiet server.
			foreach (NetConfServerFault fault in _faults)
			{
				_ = connector.Server.Faults.Take(fault);
			}

			// Every slot of the protocol on the device is free: as many sessions as there are slots open at once.
			List<INetConfSession> held = [];
			try
			{
				for (int i = 0; i < USERS; i++)
				{
					held.Add(await client.OpenAsync(NetConfTranscriptFolder.Target, bound.Token).WaitAsync(TimeSpan.FromSeconds(20), bound.Token));
				}
			}
			finally
			{
				foreach (INetConfSession session in held)
				{
					await session.DisposeAsync();
				}
			}
		}

		await connector.Serving.WaitAsync(TimeSpan.FromSeconds(20), bound.Token);
		Assert.All(connector.Streams, static stream => Assert.True(stream.Disposed, "A stream was not disposed."));
		Assert.Null(connector.Server.Locks.Owner("running"));
		Assert.Null(connector.Server.Locks.Owner("candidate"));
	}

	private static async Task UseAsync(INetConfClient client, NetConfLoopbackServer server, Random random, CancellationToken cancellationToken)
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			if (random.Next(3) == 0)
			{
				server.Inject(_faults[random.Next(_faults.Length)]);
			}

			using CancellationTokenSource gaveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			if (random.Next(3) == 0)
			{
				gaveUp.CancelAfter(TimeSpan.FromMilliseconds(random.Next(0, 30)));
			}

			try
			{
				switch (random.Next(3))
				{
					case 0:
						_ = await client.GetConfigAsync(NetConfTranscriptFolder.Target, NetConfDatastore.Running, cancellationToken: gaveUp.Token).ConfigureAwait(false);
						break;
					case 1:
						_ = await client.ApplyChangeAsync(NetConfTranscriptFolder.Target, new() { ConfigXml = "<system xmlns=\"urn:example\"><name>x</name></system>" }, gaveUp.Token).ConfigureAwait(false);
						break;
					default:
						await using (INetConfSession session = await client.OpenAsync(NetConfTranscriptFolder.Target, gaveUp.Token).ConfigureAwait(false))
						{
							_ = await session.GetAsync(cancellationToken: gaveUp.Token).ConfigureAwait(false);
							_ = await session.EditConfigAsync(new() { ConfigXml = "<system xmlns=\"urn:example\"><name>y</name></system>" }, gaveUp.Token).ConfigureAwait(false);
						}

						break;
				}
			}
			catch (NetTillerException)
			{
				// A documented failure of a faulty server.
			}
			catch (OperationCanceledException) when (gaveUp.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				// The caller gave up.
			}
		}
	}

	// One in-memory channel pair for each connect, keeping what the test asks about afterwards.
	private sealed class Connector : INetConfConnector, IAsyncDisposable
	{
		private readonly ConcurrentQueue<InMemoryChannelPair> _pairs = new();

		private readonly ConcurrentQueue<Task> _serving = new();

		internal Connector() => Server = new();

		internal NetConfLoopbackServer Server { get; }

		internal ConcurrentQueue<TrackedStream> Streams { get; } = new();

		internal Task Serving => Task.WhenAll(_serving);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector keeps each pair; the client disposes the stream.")]
		public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			InMemoryChannelPair pair = new(DeviceChannelKind.Service, faults: Server.ChannelFaults);
			_pairs.Enqueue(pair);
			_serving.Enqueue(Server.ServeAsync(pair.ServerStream, CancellationToken.None));
			TrackedStream stream = new(pair);
			Streams.Enqueue(stream);
			return ValueTask.FromResult<Stream>(stream);
		}

		public async ValueTask DisposeAsync()
		{
			foreach (InMemoryChannelPair pair in _pairs)
			{
				await pair.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// The client end of a pair. Disposing it closes the pair, as closing a socket does, so that the server sees the end of the session.
	private sealed class TrackedStream(InMemoryChannelPair pair) : Stream
	{
		private Stream Inner => pair.Channel.Stream;

		public bool Disposed { get; private set; }

		public override bool CanRead => Inner.CanRead;

		public override bool CanWrite => Inner.CanWrite;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count) => Inner.Read(buffer, offset, count);

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => Inner.ReadAsync(buffer, cancellationToken);

		public override void Write(byte[] buffer, int offset, int count) => Inner.Write(buffer, offset, count);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => Inner.WriteAsync(buffer, cancellationToken);

		public override Task FlushAsync(CancellationToken cancellationToken) => Inner.FlushAsync(cancellationToken);

		public override void Flush() => Inner.Flush();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Disposed = true;
				// Closing a pair is complete when the call returns.
				_ = pair.DisposeAsync().AsTask();
			}

			base.Dispose(disposing);
		}
	}
}
