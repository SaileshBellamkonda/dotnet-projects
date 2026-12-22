// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>The carrier a client uses when none is registered: a TCP connection.</summary>
/// <remarks>Specification: RFC 4253 section 4.</remarks>
internal sealed class SshTcpConnector : ISshCarrierConnector
{
	private const string LAYER = "tcp";

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the carrier owns it.")]
	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		TcpClient client = target is IPEndPoint address ? new TcpClient(address.AddressFamily) : new TcpClient();

		try
		{
			switch (target)
			{
				case DnsEndPoint name:
					await client.ConnectAsync(name.Host, name.Port, cancellationToken).ConfigureAwait(false);
					break;
				case IPEndPoint endpoint:
					await client.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
					break;
				default:
					throw new SshCarrierException("TCP reaches a host name or an address only.") { Layer = LAYER };
			}

			// Keystrokes and small requests go out at once.
			client.NoDelay = true;

			return new Carrier(client);
		}
		catch (SocketException exception)
		{
			client.Dispose();

			throw new SshCarrierException("The server could not be reached over TCP.", exception) { Layer = LAYER };
		}
		catch
		{
			client.Dispose();

			throw;
		}
	}

	private sealed class Carrier : ISshCarrier
	{
		private readonly TcpClient _client;
		private readonly Bytes _stream;

		public Carrier(TcpClient client)
		{
			_client = client;
			_stream = new Bytes(this, client.GetStream());
			RemoteEndPoint = client.Client.RemoteEndPoint;
			LocalEndPoint = client.Client.LocalEndPoint;
		}

		public Stream Stream => _stream;

		public EndPoint? RemoteEndPoint { get; }

		public EndPoint? LocalEndPoint { get; }

		public bool Disposed { get; private set; }

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(Disposed, this);
			cancellationToken.ThrowIfCancellationRequested();

			try
			{
				_client.Client.Shutdown(SocketShutdown.Send);
			}
			catch (SocketException exception)
			{
				throw Lost(exception);
			}

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync()
		{
			// The stream closes the carrier and does nothing more, so the two end each other once.
			_stream.Dispose();

			return ValueTask.CompletedTask;
		}

		private void Close()
		{
			Disposed = true;
			_client.Dispose();
		}

		private static SshDisconnectedException Lost(Exception cause) =>
			new("The TCP connection was lost.", cause) { DisconnectReason = SshDisconnectReason.ConnectionLost };

		// Says what the contract of a carrier asks of a stream: a lost connection is a disconnect, a closed one is disposed.
		private sealed class Bytes(Carrier owner, NetworkStream inner) : Stream
		{
			public override bool CanRead => !owner.Disposed;

			public override bool CanSeek => false;

			public override bool CanWrite => !owner.Disposed;

			public override long Length => throw new NotSupportedException();

			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			{
				ObjectDisposedException.ThrowIf(owner.Disposed, owner);

				try
				{
					return await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
				}
				catch (IOException exception)
				{
					ObjectDisposedException.ThrowIf(owner.Disposed, owner);

					throw Lost(exception);
				}
			}

			public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
			{
				ObjectDisposedException.ThrowIf(owner.Disposed, owner);

				try
				{
					await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
				}
				catch (IOException exception)
				{
					ObjectDisposedException.ThrowIf(owner.Disposed, owner);

					throw Lost(exception);
				}
			}

			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override int Read(byte[] buffer, int offset, int count) =>
				ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

			public override void Write(byte[] buffer, int offset, int count) =>
				WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

			public override void Flush()
			{
			}

			public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

			public override void SetLength(long value) => throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					owner.Close();
				}

				base.Dispose(disposing);
			}
		}
	}
}
