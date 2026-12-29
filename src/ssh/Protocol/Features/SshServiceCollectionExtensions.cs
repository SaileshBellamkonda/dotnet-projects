// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Registry;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Starts the set-up of a client or server in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServiceCollectionExtensions
{
	// The limits are one item, which the update verb changes.
	internal const string LIMITS_KEY = "limits";

	/// <summary>Adds the services of one client or server, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the client or server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that client or server.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="services"/> is <see langword="null"/> or the name is blank.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the container is already built and the name was not added before.</exception>
	/// <remarks>
	/// <para>
	/// It registers the <see cref="ISshFeatureCatalog"/> of the container, an <see cref="ISshRegistry"/> of its own for
	/// the name (a keyed service when a name is given), the <see cref="SshLimits"/> options under the name, an
	/// <see cref="ISshRandom"/> unless the host registered one, and the check that stops the host at start while a
	/// problem is open. Calling it again with the same name adds nothing.
	/// </para>
	/// </remarks>
	public static ISshBuilder AddSsh(this IServiceCollection services, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		if (name is not null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(name);
		}

		SshBuilder builder = new(services, name);

		if (SshFeatureSetup.Find(services)?.Names.Contains(name) == true)
		{
			return builder;
		}

		SshFeatureSetup setup = SshFeatureSetup.ForWriting(services);
		_ = setup.TryAddName(name);
		services.AddOptions<SshLimits>(name ?? Options.DefaultName);
		services.TryAddSingleton<ISshRandom, SshSystemRandom>();
		services.TryAddSingleton(static _ => new SshDirectAuditRecorders());
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshRegistry>(provider => SshRegistryComposer.Compose(provider, null, setup))
			: ServiceDescriptor.KeyedSingleton<ISshRegistry>(name, (provider, _) => SshRegistryComposer.Compose(provider, name, setup)));
		_ = builder.RecordFeature(SshFeatureSeams.LIMITS, LIMITS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, SshBuiltIns.OWNER);
		SshBuiltIns.Add(builder);

		return builder;
	}
}
