// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Says which server certificate a session accepts, for the control connection and every data connection alike.</summary>
internal static class FtpCertificatePolicy
{
	// The characters of a SHA-256 digest in hexadecimal
	private const int THUMBPRINT_LENGTH = 64;

	/// <summary>Accepts the certificate that the connection pins, or without a pin one that the operating system accepts.</summary>
	/// <param name="certificate">What the server presented.</param>
	/// <param name="errors">What the operating system found wrong with it: its chain, revocation, lifetime or name.</param>
	/// <param name="thumbprint">The pin of <see cref="Normalize"/>, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> to go on with the handshake.</returns>
	/// <remarks>
	/// The pin names one certificate by the SHA-256 digest of its whole encoding. It is accepted whatever the operating system says about it,
	/// an expired one or one of another name included, and every other certificate is refused, a trusted one too.
	/// </remarks>
	public static bool Accepts(X509Certificate? certificate, SslPolicyErrors errors, string? thumbprint)
		=> certificate is not null
			&& (thumbprint is null
				? errors == SslPolicyErrors.None
				: string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), thumbprint, StringComparison.OrdinalIgnoreCase));

	/// <summary>Reads a thumbprint as tools print it, with or without colons or spaces.</summary>
	/// <param name="setting">The setting of the connection.</param>
	/// <returns>The 64 hexadecimal characters in upper case, or <see langword="null"/> when the setting is no SHA-256 thumbprint.</returns>
	public static string? Normalize(string setting)
	{
		string digits = setting.Replace(":", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
		return digits.Length == THUMBPRINT_LENGTH && digits.All(char.IsAsciiHexDigit) ? digits.ToUpperInvariant() : null;
	}
}
