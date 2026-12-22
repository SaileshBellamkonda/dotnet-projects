// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Apps.Cli.Ssh.Doubles;

/// <summary>
/// A loopback port that test servers listen on. It outlives a server, so that the next one can take its place with
/// another host key.
/// </summary>
internal sealed class Loopback : ISshServerListenerFactory, IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

	public Loopback() => _listener.Start();

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets or sets after how many bytes from the server a connection made from now on is reset.</summary>
	public long? CutAfter { get; set; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshServerListener>(new Listener(this));

	public void Dispose() => _listener.Dispose();

	private sealed class Listener(Loopback owner) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => owner._listener.LocalEndpoint;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier owns the client.")]
		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return new SocketCarrier(await owner._listener.AcceptTcpClientAsync(either.Token).ConfigureAwait(false), owner.CutAfter);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(Listener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync().ConfigureAwait(false);
			_disposed.Dispose();
		}
	}

	private sealed class SocketCarrier : ISshCarrier
	{
		private readonly TcpClient _client;

		public SocketCarrier(TcpClient client, long? cutAfter)
		{
			_client = client;
			NetworkStream stream = client.GetStream();
			Stream = cutAfter is long limit ? new CutStream(stream, client, limit) : stream;
		}

		public Stream Stream { get; }

		public EndPoint? RemoteEndPoint => _client.Client.RemoteEndPoint;

		public EndPoint? LocalEndPoint => _client.Client.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			_client.Client.Shutdown(SocketShutdown.Send);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync()
		{
			_client.Dispose();

			return ValueTask.CompletedTask;
		}
	}

	/// <summary>Resets the connection instead of writing past a number of bytes.</summary>
	private sealed class CutStream(Stream inner, TcpClient client, long limit) : Stream
	{
		private long _left = limit;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.ReadAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (buffer.Length > _left)
			{
				_left = 0;
				client.Client.Close(timeout: 0);

				throw new IOException("The test reset the connection.");
			}

			_left -= buffer.Length;
			await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
		}

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override void Flush() => inner.Flush();

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream has no synchronous writes.");

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
