// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client.Tests.Doubles;

/// <summary>
/// A client connection with one channel: what is written to the channel arrives at <see cref="Peer"/>.
/// </summary>
internal sealed class FakeConnection : ISshConnection
{
	private readonly InMemoryCarrier _local;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns both ends.")]
	public FakeConnection()
	{
		(_local, Peer) = InMemoryCarrier.CreatePair();
		Channel = new FakeChannel(this, _local);
	}

	public InMemoryCarrier Peer { get; }

	public FakeChannel Channel { get; }

	/// <summary>Gets the channel types that were asked for.</summary>
	public ConcurrentQueue<string> Opened { get; } = new();

	public bool IsServer => false;

	public string? UserName => "tester";

	public ReadOnlyMemory<byte> SessionId { get; } = new byte[32];

	public SshNegotiatedAlgorithms Algorithms => throw new NotSupportedException();

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; } = new Dictionary<string, ReadOnlyMemory<byte>>();

	public Task Closed => Channel.Closed;

	public ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		Opened.Enqueue(channelType);

		return ValueTask.FromResult<ISshChannel>(Channel);
	}

	public ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default) =>
		DisposeAsync();

	public async ValueTask DisposeAsync()
	{
		await Channel.DisposeAsync();
		await Peer.DisposeAsync();
	}

	internal sealed class FakeChannel(FakeConnection connection, InMemoryCarrier carrier) : ISshChannel
	{
		private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets the requests that were sent on the channel.</summary>
		public ConcurrentQueue<SshRequest> Requests { get; } = new();

		/// <summary>Gets or sets a value that says whether the server refuses them.</summary>
		public bool Refuses { get; set; }

		public ISshConnection Connection => connection;

		public string ChannelType => "session";

		public ReadOnlyMemory<byte> PeerData => default;

		public Task Closed => _closed.Task;

		public Stream Stream => carrier.Stream;

		public Stream GetExtendedDataStream(uint dataType) => Stream.Null;

		public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Enqueue(request);

			return ValueTask.FromResult(!Refuses);
		}

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => carrier.CompleteWritesAsync(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			await carrier.DisposeAsync();
			_closed.TrySetResult();
		}
	}
}
