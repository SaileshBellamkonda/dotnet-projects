// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// What a verifier names of a certificate in the audit of a login.
/// </summary>
/// <remarks>
/// <para>
/// They are set only once the signature of a trusted authority has been verified, and for a refused certificate too.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshCertificateAuditProperties
{
	/// <summary>The serial number, in decimal.</summary>
	public const string CERTIFICATE_SERIAL_NUMBER = "certificate-serial-number";

	/// <summary>The identifier the authority gave, escaped and cut.</summary>
	public const string CERTIFICATE_IDENTIFIER = "certificate-identifier";

	/// <summary>The SHA-256 fingerprint of the key of the authority.</summary>
	public const string CERTIFICATE_AUTHORITY = "certificate-authority";
}
