// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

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
	/// <summary>
	/// Adds the RSA with SHA-2 and the ECDSA certificate algorithms and key types, in both forms, and the composite
	/// certificate where the composite key type has been added before.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// <c>ssh-mldsa87-p384-cert</c> is added only where the key type <c>ssh-mldsa87-p384</c> is registered when this is
	/// called, so add the composite signatures first. A verifier accepts such a certificate only when its
	/// <see cref="SshCertificateTrustOptions.KeyTypes"/> names it.
	/// </para>
	/// </remarks>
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

		AddComposite(scope, owner);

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

	// The composite key is verified and read by the package that adds it, which this one does not reference: the
	// certificate name asks the registry for it at the time of use, and is left out where the key was never added.
	private static void AddComposite(ISshAlgorithmsBuilder scope, string owner)
	{
		ISshFeatureCatalog? catalog = scope.Services
			.LastOrDefault(static service => service.ServiceType == typeof(ISshFeatureCatalog) && !service.IsKeyedService)
			?.ImplementationInstance as ISshFeatureCatalog;

		if (catalog?.Has(SshFeatureSeams.KEY_TYPE, SshCertificateFormat.COMPOSITE, scope.Name) != true)
		{
			return;
		}

		SshCertificateFormat format = SshCertificateFormat.Of(SshCertificateFormat.COMPOSITE, SshCertificateFormat.STANDARD);
		string? builder = scope.Name;

		scope.AddKeyType(owner, format.Name, provider => new SshCertificateKeyType(
			format,
			() => Registry(provider, builder).KeyTypes.TryGet(SshCertificateFormat.COMPOSITE, out ISshKeyType? type) ? type : null));
		scope.AddPublicKeyAlgorithm(owner, format.Name, provider => new SshCertificateAlgorithm(
			format.Name,
			format.Name,
			SshCertificateFormat.COMPOSITE,
			() => Registry(provider, builder).PublicKeyAlgorithms.TryGet(SshCertificateFormat.COMPOSITE, out ISshPublicKeyAlgorithm? algorithm)
				? algorithm
				: null));
	}

	private static ISshRegistry Registry(IServiceProvider provider, string? builder) =>
		builder is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(builder);
}
