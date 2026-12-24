// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Turns certificates on for a client or a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1 and 6.
/// </para>
/// </remarks>
public static class SshCertificateAlgorithmsBuilderExtensions
{
	/// <summary>Adds the RSA with SHA-2 and the ECDSA certificate algorithms and key types, in both forms.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddCertificates(this ISshAlgorithmsBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		foreach (string suffix in (string[])[SshCertificateFormat.STANDARD, SshCertificateFormat.Vendor])
		{
			foreach (string plain in SshCertificateFormat.PlainTypes.Where(static type => type != SshCertificateFormat.DSA))
			{
				SshCertificateFormat format = SshCertificateFormat.Of(plain, suffix);
				scope.AddKeyType(owner, new SshCertificateKeyType(format));

				foreach (string signature in SshCertificateFormat.SignatureAlgorithms(plain).Where(static name => name != SshCertificateFormat.RSA))
				{
					scope.AddPublicKeyAlgorithm(owner, new SshCertificateAlgorithm(signature + suffix, format.Name, signature));
				}
			}
		}

		return scope;
	}

	/// <summary>
	/// Adds <c>ssh-rsa-cert</c>, which signs with SHA-1, and <c>ssh-dss-cert</c>, in both forms.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// A verifier accepts a DSA certificate only when its <see cref="SshCertificateTrustOptions.KeyTypes"/> lists it too.
	/// </remarks>
	public static ISshAlgorithmsBuilder AddWeakCertificateAlgorithms(this ISshAlgorithmsBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		foreach (string suffix in (string[])[SshCertificateFormat.STANDARD, SshCertificateFormat.Vendor])
		{
			foreach (string plain in (string[])[SshCertificateFormat.RSA, SshCertificateFormat.DSA])
			{
				// For these two the type name is also the name of the algorithm that signs with SHA-1.
				SshCertificateFormat format = SshCertificateFormat.Of(plain, suffix);
				scope.AddKeyType(owner, new SshCertificateKeyType(format));
				scope.AddPublicKeyAlgorithm(owner, new SshCertificateAlgorithm(format.Name, format.Name, plain));
			}
		}

		return scope;
	}
}
