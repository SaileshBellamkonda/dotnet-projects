// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// Takes TLS on a carrier a server accepted.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTlsCarrierLayer : ISshCarrierLayer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshTlsCarrierLayer"/> class.
	/// </summary>
	/// <param name="options">The certificate and the checks.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, or the certificate has no private key.
	/// </exception>
	public SshTlsCarrierLayer(SshTlsServerOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
