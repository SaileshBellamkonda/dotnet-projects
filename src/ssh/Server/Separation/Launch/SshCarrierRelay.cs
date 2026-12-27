// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Carries the bytes between a carrier and a socket: that of a network process, or the feed of a front end.</summary>
/// <remarks>
/// <para>For a carrier with layers or one that is no accepted socket. The layers stay in this process.</para>
/// <para>The pair of sockets is that of socketpair(2).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshCarrierRelay : IAsyncDisposable
{
	// How long what the network process wrote may take to reach the client once that process is gone.
	private static readonly TimeSpan Drain = TimeSpan.FromSeconds(10);

	// How often the other side is looked at while bytes are on their way to the client.
	private static readonly TimeSpan Look = TimeSpan.FromSeconds(1);

	private readonly CancellationTokenSource _stop = new();
	private readonly Stream _near;
	private readonly SafeHandle? _far;
	private readonly Func<ValueTask> _endSending;
	private readonly Func<bool> _peerHasClosed;
	private readonly Task _fromClient;
	private readonly Task _toClient;

	private SshCarrierRelay(
		ISshCarrier carrier,
		Stream near,
		SafeHandle? far,
		Func<ValueTask> endSending,
		Func<bool> peerHasClosed)
	{
		_near = near;
		_far = far;
		_endSending = endSending;
		_peerHasClosed = peerHasClosed;
		CancellationToken stop = _stop.Token;
		_fromClient = FromClientAsync(carrier, stop);
		_toClient = ToClientAsync(carrier, stop);
	}

	/// <summary>Gets the end the network process is given; only for a relay that <see cref="Start"/> made.</summary>
	public SafeHandle Descriptor => _far ?? throw new InvalidOperationException("The other end of this relay is connected already.");

	/// <summary>Gets the other end of a relay over a pipe.</summary>
	/// <value>A handle this process never used, which is handed to another process.</value>
	public SafePipeHandle Pipe => (SafePipeHandle)Descriptor;

	/// <summary>Starts to relay a carrier over a socket pair; the other end is <see cref="Descriptor"/>.</summary>
	/// <param name="carrier">The client's carrier, which the caller disposes of after the relay.</param>
	/// <returns>The relay.</returns>
	/// <exception cref="IOException">Thrown when the socket pair cannot be opened.</exception>
	[SupportedOSPlatform("linux")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes both ends.")]
	public static SshCarrierRelay Start(ISshCarrier carrier)
	{
		Span<int> ends = stackalloc int[2];

		if (SshSeparationNative.SocketPair(SshSeparationNative.AF_UNIX, SshSeparationNative.SOCK_STREAM | SshSeparationNative.SOCK_CLOEXEC, 0, ends) != 0)
		{
			throw new IOException("Could not open a socket pair.", Marshal.GetLastPInvokeError());
		}

		SafeSocketHandle far = new(ends[1], ownsHandle: true);
		NetworkStream near = new(new Socket(new SafeSocketHandle(ends[0], ownsHandle: true)), ownsSocket: true);

		return OverSocket(carrier, near, far);
	}

	/// <summary>Starts to relay a carrier over a pipe pair; the other end is <see cref="Pipe"/>.</summary>
	/// <param name="carrier">The client's carrier, which the caller disposes of after the relay.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the relay.</returns>
	/// <exception cref="IOException">Thrown when the pipe cannot be made.</exception>
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes both ends.")]
	public static async Task<SshCarrierRelay> StartPipeAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		(NamedPipeServerStream near, SafePipeHandle far) = await SshWindowsPipePair.CreateAsync(inheritable: false, cancellationToken).ConfigureAwait(false);

		return OverPipe(carrier, near, near.SafePipeHandle, far);
	}

	/// <summary>Relays a carrier over a connected socket stream.</summary>
	/// <param name="carrier">The client's carrier.</param>
	/// <param name="near">The connected socket, which the relay disposes of.</param>
	/// <returns>The relay.</returns>
	[SupportedOSPlatform("linux")]
	public static SshCarrierRelay Over(ISshCarrier carrier, NetworkStream near) => OverSocket(carrier, near, far: null);

	/// <summary>Relays a carrier over a connected pipe stream.</summary>
	/// <param name="carrier">The client's carrier.</param>
	/// <param name="near">The connected pipe, which the relay disposes of.</param>
	/// <param name="handle">The handle of that pipe.</param>
	/// <param name="far">The other end when this process still holds it.</param>
	/// <returns>The relay.</returns>
	/// <remarks>
	/// A pipe cannot end one direction only, so the end of what the client sends closes the pipe.
	/// </remarks>
	[SupportedOSPlatform("windows")]
	public static SshCarrierRelay OverPipe(ISshCarrier carrier, Stream near, SafePipeHandle handle, SafePipeHandle? far = null) =>
		new(
			carrier,
			near,
			far,
			near.DisposeAsync,
			() => handle.IsClosed
				|| (!SshWindowsSeparationNative.PeekPipe(handle, 0, 0, 0, 0, 0) && Marshal.GetLastPInvokeError() == SshWindowsSeparationNative.ERROR_BROKEN_PIPE));

	/// <summary>Waits until the other side has ended and the client had a moment to end too.</summary>
	/// <remarks>A client that stops reading holds the writes to it, so the end of the other side is looked for besides them.</remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when there is nothing left to relay.</returns>
	public async Task WaitForEndAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			while (!_toClient.IsCompleted && !_peerHasClosed())
			{
				await Task.WhenAny(_toClient, Task.Delay(Look, cancellationToken)).ConfigureAwait(false);
				cancellationToken.ThrowIfCancellationRequested();
			}

			await _toClient.WaitAsync(Drain, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.None);
			await _fromClient.WaitAsync(Drain, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.None);
		}
		catch (TimeoutException)
		{
			// The client takes no more, or does not close its side; what is left is given up.
			await _stop.CancelAsync().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await _stop.CancelAsync().ConfigureAwait(false);

			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		// The network process is gone, so this was the last holder of its end.
		_far?.Dispose();
		await _toClient.WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _stop.CancelAsync().ConfigureAwait(false);
		await _near.DisposeAsync().ConfigureAwait(false);
		await Task.WhenAll(_fromClient, _toClient).WaitAsync(Drain).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_stop.Dispose();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A side that breaks ends its own direction.")]
	private async Task FromClientAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		try
		{
			await carrier.Stream.CopyToAsync(_near, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A carrier that broke ends the direction as one that ended does.
		}

		// The network process would otherwise wait for a client that is gone, and the relay for that process.
		await _endSending().ConfigureAwait(false);
	}

	[SupportedOSPlatform("linux")]
	private static SshCarrierRelay OverSocket(ISshCarrier carrier, NetworkStream near, SafeHandle? far) =>
		new(
			carrier,
			near,
			far,
			() =>
			{
				try
				{
					near.Socket.Shutdown(SocketShutdown.Send);
				}
				catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
				{
					// The process is gone already.
				}

				return ValueTask.CompletedTask;
			},
			() => PeerHasClosed(near));

	// poll(2): POLLRDHUP says that the peer closed or ended its writing, whatever is left to be read.
	[SupportedOSPlatform("linux")]
	private static bool PeerHasClosed(NetworkStream near)
	{
		try
		{
			return SshSeparationNative.PeerHasClosed(near.Socket.SafeHandle);
		}
		catch (ObjectDisposedException)
		{
			return true;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A side that breaks ends its own direction.")]
	private async Task ToClientAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		try
		{
			await _near.CopyToAsync(carrier.Stream, cancellationToken).ConfigureAwait(false);
			await carrier.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Nobody is left to write to.
		}
	}
}
