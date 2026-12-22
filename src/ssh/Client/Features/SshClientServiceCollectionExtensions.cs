// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connection;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// Starts the set-up of a client in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshClientServiceCollectionExtensions
{
	// The options are one item, which the update verb changes.
	internal const string OPTIONS_KEY = "client-authentication";

	private const string OWNER = "GoldBull.Ssh.Client";

	/// <summary>Adds the services of one client, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the client, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that client.</returns>
	/// <remarks>
	/// <para>
	/// It does what <c>AddSsh</c> does and registers the client, its
	/// connection pool and its session client under the name. Calling it again with the same name adds nothing.
	/// </para>
	/// <para>
	/// What measures time, the pool and its policies among it, reads the <see cref="TimeProvider"/> of the container,
	/// and the system clock when none is registered. A plug-in that measures time takes it from there too.
	/// </para>
	/// <para>
	/// The client logs through the <c>ILoggerFactory</c> of the container, and nothing when none is registered.
	/// </para>
	/// </remarks>
	public static ISshClientBuilder AddSshClient(this IServiceCollection services, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddSsh(name);
		SshClientBuilder builder = new(services, name);
		SshClientSetup setup = SshClientSetup.For(services);

		if (!setup.TryAddClient(name))
		{
			return builder;
		}

		services.AddOptions<SshClientAuthenticationOptions>(name ?? Options.DefaultName);
		builder.RecordFeature(SshClientFeatureSeams.AUTHENTICATION_OPTIONS, OPTIONS_KEY, SshFeatureAction.Added, SshFeatureScope.Builder, OWNER);
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshClient>(provider => new SshClient(provider, null, setup.Methods(provider, null)))
			: ServiceDescriptor.KeyedSingleton<ISshClient>(name, (provider, _) => new SshClient(provider, name, setup.Methods(provider, name))));

		return builder;
	}
}
