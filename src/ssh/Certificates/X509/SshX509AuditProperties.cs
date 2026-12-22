// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The names under which an audit event identifies a certificate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 5; RFC 5280 section 4.1.2.2, issuer and serial number identify a certificate.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshX509AuditProperties
{
	/// <summary>The issuer's distinguished name.</summary>
	public const string CERTIFICATE_ISSUER = "certificate-issuer";

	/// <summary>The serial number in hexadecimal.</summary>
	public const string CERTIFICATE_SERIAL_NUMBER = "certificate-serial-number";
}
