// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// Reaches servers that expect SSH inside TLS.
/// </summary>
/// <remarks>
/// <para>
/// The TLS versions and cipher suites are those of .NET and the operating system.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshTlsCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "tls";

	/// <summary>
	/// Initializes a new instance of the <see cref="SshTlsCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The checks of the certificate; <see langword="null"/> keeps the defaults.</param>
	/// <param name="inner">What opens the carrier under TLS; <see langword="null"/> connects to the target over TCP.</param>
	public SshTlsCarrierConnector(SshTlsClientOptions? options = null, ISshCarrierConnector? inner = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="SshCarrierException">
	/// Thrown when TLS cannot be set up. For a certificate that is refused its inner exception is an
	/// <c>AuthenticationException</c>.
	/// </exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
