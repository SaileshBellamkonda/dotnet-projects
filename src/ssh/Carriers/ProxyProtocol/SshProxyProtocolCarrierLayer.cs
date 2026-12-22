// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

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
/// connection.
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

	/// <summary>Initializes a new instance of the <see cref="SshProxyProtocolCarrierLayer"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when no relay is trusted, when the time limit is below 3 seconds or when the length limit is not positive.
	/// </exception>
	public SshProxyProtocolCarrierLayer(SshProxyProtocolOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
