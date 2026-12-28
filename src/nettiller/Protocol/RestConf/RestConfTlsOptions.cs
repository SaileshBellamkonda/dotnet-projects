// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// How a RESTCONF connection trusts the server. TLS 1.2 is the oldest version that is spoken, whatever these say.
/// </summary>
/// <remarks>Specification: RFC 8040 section 2.</remarks>
public sealed class RestConfTlsOptions
{
	/// <summary>Gets or sets how the certificate of the server is trusted.</summary>
	/// <value><see cref="RestConfTrustMode.System"/> by default.</value>
	public RestConfTrustMode TrustMode { get; set; }

	/// <summary>Gets the pins: the SHA-256 of the subject public key info of a certificate, in base64.</summary>
	/// <value>Empty by default. It has to be empty with <see cref="RestConfTrustMode.System"/> and must not be empty otherwise.</value>
	/// <remarks>
	/// A pin on the certificate of the server identifies its key, so its host name and validity period are not judged. A pin on an issuer needs that certificate, sent by the server or held in a certificate store of the system (many servers leave their root out, so pin an intermediate or the server itself), a verified path from the certificate of the server to it,
	/// a validity period that holds now, the host name of the device and, with <see cref="CheckRevocation"/>, no revocation.
	/// </remarks>
	public IList<string> ServerCertificatePins { get; } = [];

	/// <summary>Gets or sets a value indicating whether any certificate is accepted.</summary>
	/// <value><see langword="false"/> by default. It is allowed with <see cref="RestConfTrustMode.System"/> only.</value>
	/// <remarks>The credential of a call then goes to whoever answers. Each connection logs a warning.</remarks>
	public bool AllowUntrustedServerCertificate { get; set; }

	/// <summary>Gets or sets a value indicating whether the revocation of a certificate is checked.</summary>
	/// <value><see langword="true"/> by default.</value>
	/// <remarks>
	/// A status that cannot be learned refuses the server: a certificate that names no revocation list or responder, and one whose list or responder does not answer within 10 seconds. It applies to the validation of the platform and
	/// to the path under a pinned issuer, and not to a pin on the certificate of the server.
	/// The platform asks only on a path that ends at a root, so under a pinned issuer the root has to be sent by the server or be in the certificate store.
	/// </remarks>
	public bool CheckRevocation { get; set; } = true;
}
