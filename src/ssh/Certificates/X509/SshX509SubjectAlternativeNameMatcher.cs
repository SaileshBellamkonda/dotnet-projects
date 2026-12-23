// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The name matcher used unless another is set. A host name is compared with the dNSName entries of the subject
/// alternative name and an address with the iPAddress entries; the common name is not used.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 4; RFC 5280 section 4.2.1.6.
/// </para>
/// </remarks>
public sealed class SshX509SubjectAlternativeNameMatcher : ISshX509NameMatcher
{
	/// <inheritdoc />
	public bool Matches(X509Certificate2 certificate, string hostName)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		ArgumentNullException.ThrowIfNull(hostName);

		try
		{
			// dNSName entries with a wildcard as the whole left-most label (RFC 6125 section 6.4.3), and iPAddress entries.
			return certificate.MatchesHostname(hostName, allowWildcards: true, allowCommonName: false);
		}
		catch (Exception exception) when (exception is ArgumentException or CryptographicException)
		{
			return false;
		}
	}
}
