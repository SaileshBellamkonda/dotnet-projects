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
		Add(
			scope,
			owner,
			configure,
			SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP256,
			SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP384,
			SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP521,
			SshX509AlgorithmNames.X509V3_RSA2048_SHA256);

	/// <summary>Adds the legacy <c>x509v3-ssh-rsa</c> and <c>x509v3-ssh-dss</c>, which sign with SHA-1.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that registers them.</param>
	/// <param name="configure">Changes the limits on a received chain.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddX509Sha1Algorithms(this ISshAlgorithmsBuilder scope, string owner, Action<SshX509Limits>? configure = null) =>
		Add(scope, owner, configure, SshX509AlgorithmNames.X509V3_SSH_RSA, SshX509AlgorithmNames.X509V3_SSH_DSS);

	private static ISshAlgorithmsBuilder Add(
		ISshAlgorithmsBuilder scope,
		string owner,
		Action<SshX509Limits>? configure,
		params ReadOnlySpan<string> names)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		SshX509Limits limits = new();
		configure?.Invoke(limits);

		foreach (string name in names)
		{
			if (SshX509Format.TryGet(name, out SshX509Format? format))
			{
				SshX509Algorithm algorithm = new(format, limits);
				scope.AddKeyType(owner, algorithm).AddPublicKeyAlgorithm(owner, algorithm);
			}
		}

		return scope;
	}
}
