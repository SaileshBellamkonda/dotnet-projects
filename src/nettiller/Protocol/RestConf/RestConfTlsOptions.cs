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
	/// A pin on the certificate of the server identifies its key, so its host name and validity period are not judged. A pin on an issuer needs the server to send that certificate (many servers leave their root out, so pin an intermediate or the server itself), a verified path from the certificate of the server to it,
	/// a validity period that holds now and the host name of the device.
	/// </remarks>
	public IList<string> ServerCertificatePins { get; } = [];

	/// <summary>Gets or sets a value indicating whether any certificate is accepted.</summary>
	/// <value><see langword="false"/> by default. It is allowed with <see cref="RestConfTrustMode.System"/> only.</value>
	/// <remarks>The credential of a call then goes to whoever answers. Each connection logs a warning.</remarks>
	public bool AllowUntrustedServerCertificate { get; set; }

	/// <summary>Gets or sets a value indicating whether the revocation of a certificate is checked.</summary>
	/// <value><see langword="false"/> by default, because a management network often cannot reach the responder, and then a check fails every connection.</value>
	/// <remarks>It is part of the validation of the platform, so it has no effect with <see cref="RestConfTrustMode.PinnedOnly"/>.</remarks>
	public bool CheckRevocation { get; set; }
}
