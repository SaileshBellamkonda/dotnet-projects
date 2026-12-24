// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// The limits on a received certificate.
/// </summary>
/// <remarks>
/// <para>
/// The key types that <see cref="SshCertificateAlgorithmsBuilderExtensions.AddCertificates"/> adds refuse an RSA key
/// under 2048 bits whatever is set here, so a smaller <see cref="MinimumRsaKeySize"/> does not let one log in.
/// </para>
/// <para>
/// The defaults are GoldBull design: the certificate draft asks for a limit on principals and a check of key sizes and
/// gives no number.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1.1 and 3.1.
/// </para>
/// </remarks>
public sealed class SshCertificateLimits
{
	/// <summary>Gets or sets the most principals of a certificate.</summary>
	/// <value>256 by default (GoldBull design).</value>
	// Gap EXP-G28.
	public int MaximumPrincipals { get; set; } = 256;

	/// <summary>Gets or sets the longest principal, in bytes.</summary>
	/// <value>256 by default (GoldBull design).</value>
	public int MaximumPrincipalLength { get; set; } = 256;

	/// <summary>Gets or sets the smallest RSA key, the certified one and the authority's.</summary>
	/// <value>In bits; 2048 by default (GoldBull design).</value>
	public int MinimumRsaKeySize { get; set; } = 2048;
}
