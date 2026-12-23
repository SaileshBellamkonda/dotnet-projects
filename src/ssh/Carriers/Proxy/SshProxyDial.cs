// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>What the connectors of both proxies do around their handshakes.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshProxyDial
{
	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	/// <summary>Refuses settings that no connect could be made with.</summary>
	public static void Check(EndPoint proxy, TimeSpan timeout, TimeProvider time, string parameter)
	{
		if (proxy is not (DnsEndPoint { Port: > 0 } or IPEndPoint { Port: > 0 }))
		{
			throw new ArgumentException("The proxy is a host name or an address, with a port.", parameter);
		}

		ArgumentNullException.ThrowIfNull(time, parameter);

		if (timeout <= TimeSpan.Zero || timeout > LongestTimeout)
		{
			throw new ArgumentException("The handshake time must be positive.", parameter);
		}
	}

	/// <summary>Gets the proxy as messages name it.</summary>
	public static string Name(EndPoint proxy) => proxy is DnsEndPoint name ? $"{name.Host}:{name.Port}" : $"{proxy}";

	/// <summary>
	/// Runs a handshake within its time. Whatever stops it fails the connect: there is no other way to the server.
	/// </summary>
	/// <remarks>
	/// A TCP failure means that the proxy was not reached, so it is the proxy's failure. A layer above TCP that fails on
	/// the way to the proxy keeps its own name.
	/// </remarks>
	/// <param name="handshake">The work, which observes the token it is given.</param>
	/// <param name="timeout">How long it has.</param>
	/// <param name="time">The clock of the limit.</param>
	/// <param name="failed">Makes the failure of the connector from what happened and its cause.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what the handshake returned.</returns>
	public static async ValueTask<T> WithinAsync<T>(
		Func<CancellationToken, ValueTask<T>> handshake,
		TimeSpan timeout,
		TimeProvider time,
		Func<string, Exception, SshCarrierException> failed,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(timeout, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);

		try
		{
			return await handshake(either.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
			when (exception is not SshCarrierException or SshCarrierException { Layer: SshTcpCarrierConnector.LAYER_NAME })
		{
			cancellationToken.ThrowIfCancellationRequested();

			Exception cause = exception is SshCarrierException { InnerException: { } inner } ? inner : exception;

			throw failed(limit.IsCancellationRequested ? "did not answer in time" : "could not be used", cause);
		}
	}

	/// <summary>Disposes the carrier of a handshake that failed, whose failure is the one to tell.</summary>
	public static async ValueTask AbandonAsync(ISshCarrier carrier)
	{
		// A carrier that fails to close changes nothing about why the connect failed.
		await carrier.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
}
