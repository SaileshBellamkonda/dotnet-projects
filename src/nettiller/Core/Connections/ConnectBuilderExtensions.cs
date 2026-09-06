// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Extension methods that select or tune what opens the sessions of a credential domain: the session factory and the session pool.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. The session factory is an exclusive seam of the credential domain, selected with a <c>Use</c> verb; the options of the session
/// pool are tuned with an <c>Update</c> verb. The session pool is not a seam: there is no way to replace it, and the only public surface is <see cref="UpdateSessionPool"/>. Every verb documents its scope, and the
/// selections are recorded in the feature log (<see cref="FeatureCatalog"/>) under the owner of NetTiller.Core, with the name of the implementation as the key. The connect retry policy is a seam of the credential domain
/// too (<see cref="IConnectRetryPolicy"/>), but NetTiller.Core has no verb for it: the package that brings a policy brings the verb.
/// </para>
/// </remarks>
public static class ConnectBuilderExtensions
{
	/// <summary>Changes the options of the session pool of this credential domain.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">The change; it receives the options of the credential domain and typically sets the members whose names start with <c>SessionPool</c> (<see cref="NetTillerOptions.SessionPoolEnabled"/>).</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The session pool is not a seam: it is internal and cannot be replaced, so this is the only public surface over it and the call is not recorded in the feature log. The change is
	/// applied like every other configuration of the options of the domain (the named options whose name is the service key of the builder), after the changes that were registered before it, and the pool is created, or not,
	/// when the client of the domain is first resolved. An invalid value fails the validation of the options, as it does when it comes from configuration.
	/// </para>
	/// <para>
	/// <b>A window over the options, not a type of its own.</b> This verb hands the whole <see cref="NetTillerOptions"/> of the domain to the callback and does not restrict the members the callback sets: the members whose
	/// names start with <c>SessionPool</c> are the contract. A dedicated options type would copy those members and the validation of them, for a surface that is configuration first.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UpdateSessionPool(this INetTillerBuilder builder, Action<NetTillerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		_ = builder.Services.Configure(builder.Name ?? Options.DefaultName, configure);
		return builder;
	}

	/// <summary>Uses <typeparamref name="T"/> as the factory that opens the sessions, in place of the factory the credential domain had.</summary>
	/// <typeparam name="T">The factory implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The call removes every <see cref="IDeviceSessionFactory"/> registration of the credential domain of the builder and registers this one. A keyed builder registers the factory
	/// for its service key only. A factory that the default builder selected, or that the application registered without a service key, also serves every keyed domain that has none of its own, because a keyed
	/// domain builds the built-in factory over its own transport factories only while the factory of the default domain is the built-in one. The factory is read once, when the client of the domain is first resolved.
	/// </para>
	/// <para>
	/// The factory opens the connections of every operation. A file transfer asks it for a shell session when the factory is not the built-in one, which alone can open a connection without a shell. The selection is
	/// recorded for the credential domain of the builder, and a later selection from the same builder replaces it, which is information and not a problem.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseSessionFactory<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IDeviceSessionFactory
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IDeviceSessionFactory>();
			builder.Services.AddSingleton<IDeviceSessionFactory, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IDeviceSessionFactory>(builder.Name);
			builder.Services.AddKeyedSingleton<IDeviceSessionFactory, T>(builder.Name);
		}

		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.SESSION_FACTORY, FeatureNames.OfType(typeof(T)), FeatureScope.Domain);
		return builder;
	}
}
