// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// Reads the PROXY protocol header, version 1 or 2, that a trusted relay sends ahead of the client's bytes.
/// </summary>
/// <remarks>
/// <para>
/// A server adds the layer only to a listener that a relay connects to. Nothing is sent to the client before a complete
/// and valid header has arrived, so the header is never guessed at.
/// </para>
/// <para>
/// The remote and local addresses of the resulting carrier are those of the header. A version 1 <c>UNKNOWN</c> header
/// and a version 2 <c>LOCAL</c> command keep the addresses of the connection. A connection from an address that is not a
/// trusted relay, a header that is missing, malformed, partial or late, and a checksum that does not match all close the
/// connection. So does a header longer than its limit.
/// </para>
/// <para>
/// Specification: the PROXY protocol, versions 1 and 2,
/// <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/> sections 2 to 2.2.
/// </para>
/// </remarks>
public sealed class SshProxyProtocolCarrierLayer : ISshCarrierLayer
{
	/// <summary>The name of the layer in <see cref="SshCarrierException.Layer"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string LAYER_NAME = "proxy-protocol";

	private static readonly TimeSpan ShortestTimeout = TimeSpan.FromSeconds(3);

	private readonly IPNetwork[] _relays;
	private readonly TimeSpan _timeout;
	private readonly int _maximumLength;
	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="SshProxyProtocolCarrierLayer"/> class.</summary>
	/// <param name="options">The settings, which the layer copies.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when no relay is trusted or a relay network holds every address, when the time limit is below 3 seconds or
	/// longer than a timer takes, when the length limit is not positive or when there is no clock.
	/// </exception>
	public SshProxyProtocolCarrierLayer(SshProxyProtocolOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));
		_relays = [.. options.TrustedRelays];

		if (_relays.Length == 0 || _relays.Any(static network => network.PrefixLength == 0))
		{
			throw new ArgumentException("Name the relays that are trusted; a network of every address would trust every peer.", nameof(options));
		}

		if (options.HeaderTimeout < ShortestTimeout || options.HeaderTimeout.TotalMilliseconds > uint.MaxValue - 1)
		{
			throw new ArgumentException("The time limit of the header must be at least 3 seconds, within what a timer takes.", nameof(options));
		}

		if (options.MaximumHeaderLength <= 0)
		{
			throw new ArgumentException("The length limit of the header must be positive.", nameof(options));
		}

		_timeout = options.HeaderTimeout;
		_maximumLength = options.MaximumHeaderLength;
		_time = options.TimeProvider;
	}

	/// <inheritdoc/>
	/// <value>Always <see langword="true"/>: the client is the one the header names.</value>
	public bool ReplacesRemoteEndPoint => true;

	/// <inheritdoc/>
	public async ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(inner);

		try
		{
			// Before anything is read: a peer that is not a relay gets to say nothing.
			if (!IsRelay(inner.RemoteEndPoint))
			{
				throw Refused(SshProxyProtocolRefusal.UntrustedSource);
			}

			using CancellationTokenSource limit = new(_timeout, _time);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);

			try
			{
				(IPEndPoint Source, IPEndPoint Destination)? header =
					await SshProxyProtocolHeader.ReadAsync(inner.Stream, _maximumLength, either.Token).ConfigureAwait(false);

				return header is var (source, destination) ? new SshProxyProtocolCarrier(inner, source, destination) : inner;
			}
			catch (OperationCanceledException exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				throw Refused(SshProxyProtocolRefusal.TimedOut, exception);
			}
		}
		catch
		{
			await inner.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	// The message holds nothing of what was sent.
	internal static SshProxyProtocolException Refused(SshProxyProtocolRefusal reason, Exception? cause = null) =>
		new($"The PROXY protocol refused the connection: {reason}.", cause) { Layer = LAYER_NAME, Reason = reason };

	private bool IsRelay(EndPoint? remoteEndPoint)
	{
		if (remoteEndPoint is not IPEndPoint { Address: IPAddress address })
		{
			return false;
		}

		// A socket of both families gives an IPv4 peer as an IPv6 address.
		IPAddress unmapped = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

		return _relays.Any(network => network.Contains(address) || network.Contains(unmapped));
	}
}
