// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Says which users a certificate may log in as. It is the policy of the server: a trusted chain alone admits nobody.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 4.
/// </para>
/// </remarks>
public interface ISshX509UserMapper
{
	/// <summary>Checks a certificate against a user.</summary>
	/// <param name="certificate">The certificate of the client's key, whose chain has been validated.</param>
	/// <param name="userName">The user name of the request, which is untrusted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the certificate is the user's.</returns>
	ValueTask<bool> IsUserAsync(X509Certificate2 certificate, string userName, CancellationToken cancellationToken = default);
}
