// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Accepts TCP connections on one or several listening sockets.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that is still under way reads its token; it has no timer and no wait handle.")]
internal sealed class SshTcpServerListener : ISshServerListener
{
	private readonly CancellationTokenSource _disposed = new();
	private readonly Socket[] _sockets;

	// The accept of each socket that is under way, which outlives the call that started it.
	private readonly Task<Socket>?[] _accepting;

	public SshTcpServerListener(Socket[] sockets)
	{
		_sockets = sockets;
		_accepting = new Task<Socket>?[sockets.Length];
	}

	public EndPoint? LocalEndPoint => _sockets is [Socket only] ? only.LocalEndPoint : null;

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);

		for (int i = 0; i < _sockets.Length; i++)
		{
			_accepting[i] ??= _sockets[i].AcceptAsync(_disposed.Token).AsTask();
		}

		Task<Task<Socket>> first = Task.WhenAny(_accepting.Select(static accept => accept!));
		Task<Socket> done = await first.WaitAsync(cancellationToken).ConfigureAwait(false);
		_accepting[Array.IndexOf(_accepting, done)] = null;

		try
		{
			return new SshTcpCarrier(await done.ConfigureAwait(false));
		}
		catch (Exception exception) when (_disposed.IsCancellationRequested
			&& exception is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			throw new ObjectDisposedException(nameof(SshTcpServerListener), exception);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An accept that was under way is observed and what it got is closed.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "An accept that fails here has nothing to close.")]
	public async ValueTask DisposeAsync()
	{
		if (_disposed.IsCancellationRequested)
		{
			return;
		}

		await _disposed.CancelAsync().ConfigureAwait(false);

		foreach (Socket socket in _sockets)
		{
			socket.Dispose();
		}

		foreach (Task<Socket>? accept in _accepting)
		{
			if (accept is null)
			{
				continue;
			}

			try
			{
				(await accept.ConfigureAwait(false)).Dispose();
			}
			catch (Exception)
			{
				// It ended with the listener.
			}
		}
	}

	internal sealed class SshTcpCarrier : ISshSocketCarrier
	{
		private readonly Socket _socket;
		private readonly NetworkStream _stream;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier disposes the stream, which owns the socket.")]
		public SshTcpCarrier(Socket socket)
		{
			try
			{
				socket.NoDelay = true;
				RemoteEndPoint = Unmapped(socket.RemoteEndPoint);
				LocalEndPoint = Unmapped(socket.LocalEndPoint);
				_socket = socket;
				_stream = new NetworkStream(socket, ownsSocket: true);
			}
			catch
			{
				socket.Dispose();

				throw;
			}
		}

		public Stream Stream => _stream;

		/// <summary>Gets the accepted socket, which a separated server hands to its network process.</summary>
		public Socket Socket => _socket;

		public EndPoint? RemoteEndPoint { get; }

		public EndPoint? LocalEndPoint { get; }

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			_socket.Shutdown(SocketShutdown.Send);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => _stream.DisposeAsync();

		// An IPv4 peer of a dual-mode socket has an IPv6 form of its address.
		private static EndPoint? Unmapped(EndPoint? endPoint) =>
			endPoint is IPEndPoint { Address.IsIPv4MappedToIPv6: true } mapped
				? new IPEndPoint(mapped.Address.MapToIPv4(), mapped.Port)
				: endPoint;
	}
}
