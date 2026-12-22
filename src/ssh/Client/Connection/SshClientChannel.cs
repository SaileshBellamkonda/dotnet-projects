// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A channel a client opened, with where the end of its program is kept.</summary>
/// <remarks>Specification: RFC 4254 sections 5 and 6.10.</remarks>
internal sealed class SshClientChannel(ISshConnection connection, ISshChannel inner, SshExitReport report) : ISshChannel
{
	private Action? _disposed;

	public SshExitReport Report => report;

	public ISshConnection Connection => connection;

	public string ChannelType => inner.ChannelType;

	public ReadOnlyMemory<byte> PeerData => inner.PeerData;

	public Task Closed => inner.Closed;

	public Stream Stream => inner.Stream;

	public Stream GetExtendedDataStream(uint dataType) => inner.GetExtendedDataStream(dataType);

	public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		inner.SendRequestAsync(request, cancellationToken);

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

	/// <summary>Says what is told when the holder disposes the channel.</summary>
	public void OnDisposed(Action disposed) => _disposed = disposed;

	public async ValueTask DisposeAsync()
	{
		await inner.DisposeAsync().ConfigureAwait(false);
		_disposed?.Invoke();
	}
}
