// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Gives a network process a socket for a carrier that is not one, and carries the bytes between the two.</summary>
/// <remarks>
/// <para>For a carrier with layers or one that is no accepted socket. The layers stay in this process.</para>
/// <para>The pair of sockets is that of socketpair(2).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshCarrierRelay : IAsyncDisposable
{
	// How long what the network process wrote may take to reach the client once that process is gone.
	private static readonly TimeSpan Drain = TimeSpan.FromSeconds(10);

	private readonly CancellationTokenSource _stop = new();
	private readonly NetworkStream _near;
	private readonly Task _fromClient;
	private readonly Task _toClient;

	private SshCarrierRelay(ISshCarrier carrier, NetworkStream near, SafeSocketHandle far)
	{
		_near = near;
		Descriptor = far;
		CancellationToken stop = _stop.Token;
		_fromClient = FromClientAsync(carrier, stop);
		_toClient = ToClientAsync(carrier, stop);
	}

	/// <summary>Gets the end the network process is given.</summary>
	public SafeHandle Descriptor { get; }

	/// <summary>Starts relaying a carrier, which the caller keeps and disposes after this.</summary>
	/// <param name="carrier">The carrier.</param>
	/// <returns>The relay.</returns>
	/// <exception cref="IOException">Thrown when no socket pair can be opened.</exception>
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

		return new SshCarrierRelay(carrier, near, far);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		// The network process is gone, so this was the last holder of its end.
		Descriptor.Dispose();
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
		try
		{
			_near.Socket.Shutdown(SocketShutdown.Send);
		}
		catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
		{
			// The process is gone already.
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
