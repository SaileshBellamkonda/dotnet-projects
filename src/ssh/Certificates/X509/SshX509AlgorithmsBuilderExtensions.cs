// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Adds the X.509 certificate key types and public key algorithms to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 sections 3 and 4.
/// </para>
/// </remarks>
public static class SshX509AlgorithmsBuilderExtensions
{
	/// <summary>
	/// Adds <c>x509v3-ecdsa-sha2-nistp256</c>, <c>-nistp384</c>, <c>-nistp521</c> and <c>x509v3-rsa2048-sha256</c>.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that registers them.</param>
	/// <param name="configure">Changes the limits on a received chain.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddX509Algorithms(this ISshAlgorithmsBuilder scope, string owner, Action<SshX509Limits>? configure = null) =>
		throw new NotImplementedException();

	/// <summary>Adds the legacy <c>x509v3-ssh-rsa</c> and <c>x509v3-ssh-dss</c>, which sign with SHA-1.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that registers them.</param>
	/// <param name="configure">Changes the limits on a received chain.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddX509Sha1Algorithms(this ISshAlgorithmsBuilder scope, string owner, Action<SshX509Limits>? configure = null) =>
		throw new NotImplementedException();
}
