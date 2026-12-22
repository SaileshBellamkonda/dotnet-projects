// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The limits on a certificate chain that a peer sends. They are checked while the key blob is read, before a
/// certificate is decoded or a chain is built.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 2.1. The protocol sets no limit; these are a GoldBull design.
/// </para>
/// </remarks>
public sealed class SshX509Limits
{
	/// <summary>Gets or sets the most certificates one key blob may carry.</summary>
	/// <value>The default is 10. The OCSP responses of a blob are never more than its certificates.</value>
	public int MaximumCertificates { get; set; } = 10;

	/// <summary>Gets or sets the most bytes of one certificate or one OCSP response.</summary>
	/// <value>The default is 16384.</value>
	public int MaximumCertificateLength { get; set; } = 16384;
}
