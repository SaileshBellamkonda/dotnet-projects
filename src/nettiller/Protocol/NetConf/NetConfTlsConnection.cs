// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The stream of a TLS connection. It owns the socket and the client certificate, classifies a refusal of that certificate that arrives after the handshake, and closes with <c>close_notify</c> (RFC 7589 section 4).
/// </summary>
/// <param name="secured">The authenticated stream.</param>
/// <param name="client">The TCP connection.</param>
/// <param name="certificate">The client certificate of the connection.</param>
/// <param name="timeProvider">The clock of the bounded closure.</param>
internal sealed class NetConfTlsConnection(SslStream secured, TcpClient client, NetConfClientCertificate certificate, TimeProvider timeProvider) : Stream
{
	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(2);

	private bool _open;

	private bool _disposed;

	public override bool CanRead => secured.CanRead;

	public override bool CanSeek => false;

	public override bool CanWrite => secured.CanWrite;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <summary>Says that the hello of the server has been read, after which an alert is no longer read as a refused certificate.</summary>
	internal void CompleteOpen() => _open = true;

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		try
		{
			return await secured.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException ex) when (!_open && NetConfTlsAlert.RefusesTheClientCertificate(ex))
		{
			// Under TLS 1.3 the client has finished the handshake before the server judges its certificate (RFC 9846 section 2).
			throw NetConfTlsAlert.Refusal();
		}
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override int Read(byte[] buffer, int offset, int count) => secured.Read(buffer, offset, count);

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => secured.WriteAsync(buffer, cancellationToken);

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => secured.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override void Write(byte[] buffer, int offset, int count) => secured.Write(buffer, offset, count);

	public override void Flush() => secured.Flush();

	public override Task FlushAsync(CancellationToken cancellationToken) => secured.FlushAsync(cancellationToken);

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The closure is a courtesy to the server: a broken connection, a pending write or a slow peer must not fail the disposal.")]
	public override async ValueTask DisposeAsync()
	{
		if (!_disposed)
		{
			try
			{
				await secured.ShutdownAsync().WaitAsync(_closeLimit, timeProvider).ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				// The socket is closed below.
				_ = ex;
			}
		}

		await base.DisposeAsync().ConfigureAwait(false);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			secured.Dispose();
			client.Dispose();
			certificate.Dispose();
		}

		base.Dispose(disposing);
	}
}
