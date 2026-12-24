// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>What both sides of TLS do the same.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshTlsHandshake
{
	// The longest a timer can be set for.
	private static readonly TimeSpan LongestTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	/// <summary>Refuses a time limit that no handshake could be run with.</summary>
	public static void Check(TimeSpan timeout, TimeProvider time, string parameter)
	{
		ArgumentNullException.ThrowIfNull(time, parameter);

		if (timeout <= TimeSpan.Zero || timeout > LongestTimeout)
		{
			throw new ArgumentException("The handshake time must be positive.", parameter);
		}
	}

	/// <summary>Makes a new policy that trusts these roots and no others.</summary>
	public static X509ChainPolicy TrustingOnly(X509Certificate2Collection roots, X509RevocationMode revocation)
	{
		X509ChainPolicy policy = new()
		{
			TrustMode = X509ChainTrustMode.CustomRootTrust,
			RevocationMode = revocation,
			RevocationFlag = X509RevocationFlag.ExcludeRoot,
		};
		policy.CustomTrustStore.AddRange(roots);

		return policy;
	}

	/// <summary>
	/// Sets TLS up on a carrier within its time. The carrier is taken over: the result disposes it, and a handshake that
	/// fails disposes it before the call ends.
	/// </summary>
	public static async ValueTask<ISshCarrier> RunAsync(
		ISshCarrier inner,
		Func<SslStream, CancellationToken, Task> authenticate,
		TimeSpan timeout,
		TimeProvider time,
		ILogger? logger,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(timeout, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
		SslStream? tls = null;
		SshTlsAlertStream? under = null;

		try
		{
			under = new SshTlsAlertStream(inner.Stream);
			tls = new SslStream(under, leaveInnerStreamOpen: true);
			await authenticate(tls, either.Token).ConfigureAwait(false);
			SshTlsLog.Established(logger, tls.SslProtocol.ToString());

			return new SshTlsCarrier(tls, inner);
		}
		catch (Exception exception)
		{
			if (under is not null)
			{
				// The peer learns why; a carrier that takes no more changes nothing about it.
				await under.SendHeldAsync(either.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			if (tls is not null)
			{
				await tls.DisposeAsync().ConfigureAwait(false);
			}

			// A carrier that fails to close changes nothing about why TLS was not set up.
			await inner.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			cancellationToken.ThrowIfCancellationRequested();

			// The platform wraps what the stream under it throws; a lower layer's failure keeps its own name.
			if (exception is IOException { InnerException: SshCarrierException below })
			{
				throw below;
			}

			SshTlsLog.HandshakeFailed(logger, exception.GetType().Name);

			string what = limit.IsCancellationRequested ? "TLS was not set up in time." : "TLS could not be set up.";

			throw new SshCarrierException(what, exception) { Layer = SshTlsCarrierConnector.LAYER_NAME };
		}
	}
}
