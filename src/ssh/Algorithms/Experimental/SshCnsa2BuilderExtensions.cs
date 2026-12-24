// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Algorithms.Experimental.Cnsa2;
using GoldBull.Ssh.Algorithms.Experimental.MlDsa;
using GoldBull.Ssh.Algorithms.Experimental.MlKem;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// Restricts a client or a server to the CNSA 2.0 algorithm set of its draft.
/// </summary>
/// <remarks>
/// <para>
/// Only <c>mlkem1024-sha384</c>, <c>ssh-mldsa-87</c> and AES-256 in GCM are negotiated, compression is <c>none</c>, a
/// host key is never taken on first use, and a user authenticates with a public key or a password. The start fails when
/// the platform lacks ML-KEM or ML-DSA. This is not the RFC 9212 profile, and the draft has no consensus.
/// </para>
/// <para>
/// The profile filters after registration. Of what the libraries hold, <c>AEAD_AES_256_GCM</c> as cipher and MAC,
/// <c>aes256-gcm@openssh.com</c> as cipher and no compression stay. Anything an application or another package adds
/// that is not of the set, before or after this call, stops the start of the host with a problem that names it. That
/// includes certificate algorithms: there is none for <c>ssh-mldsa-87</c>.
/// </para>
/// <para>
/// A client sends no <c>none</c> request and refuses an unknown host key, whatever its policy for unknown keys says. A
/// new key exchange that would change a cipher ends the connection.
/// </para>
/// <para>
/// Specification: draft-becker-cnsa2-ssh-profile-08 sections 4.1, 5, 6 and 8.
/// </para>
/// </remarks>
[Experimental("GBSSH012", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-algorithms.html")]
public static class SshCnsa2BuilderExtensions
{
	/// <summary>Turns the profile on. It also adds the algorithms it needs.</summary>
	/// <typeparam name="TBuilder">A client or a server builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	[Experimental("GBSSH012", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/draft-algorithms.html")]
	public static TBuilder UseCnsa2Profile<TBuilder>(this TBuilder builder, string owner)
		where TBuilder : ISshBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return builder.ConfigureAlgorithms(scope =>
		{
			IServiceCollection services = scope.Services;
			services.TryAddSingleton<ISshPostQuantumPlatform>(SshPostQuantumPlatform.Instance);
			_ = services.AddOptions<SshCnsa2Options>().ValidateOnStart();
			services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshCnsa2Options>, SshCnsa2Startup>());

			SshPureMlKemKeyExchange.Method keyExchange = SshPureMlKemKeyExchange.Methods.Single(
				static method => method.Name == SshExperimentalAlgorithmNames.MLKEM1024_SHA384);
			SshMlDsaParameterSet hostKey = SshMlDsaParameterSet.All.Single(
				static set => set.Name == SshExperimentalAlgorithmNames.SSH_MLDSA_87);

			scope
				.AddRestriction(owner, new SshCnsa2Restriction())
				.AddKeyExchange(
					owner,
					keyExchange.Name,
					provider => SshPureMlKemKeyExchange.Create(keyExchange, provider.GetRequiredService<ISshPostQuantumPlatform>()))
				.AddKeyType(owner, new SshMlDsaKeyType(hostKey))
				.AddPublicKeyAlgorithm(owner, hostKey.Name, provider => new SshMlDsaAlgorithm(hostKey, provider.GetRequiredService<ISshPostQuantumPlatform>()));
		});
	}
}
