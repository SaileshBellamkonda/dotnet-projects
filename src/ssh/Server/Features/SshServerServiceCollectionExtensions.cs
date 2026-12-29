// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.UserProcess;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// Starts the set-up of a server in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerServiceCollectionExtensions
{
	/// <summary>Adds the services of one server, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that server.</returns>
	/// <remarks>
	/// <para>
	/// It does what <c>AddSsh</c> does and registers the server as an <c>IHostedService</c>, so that it starts and
	/// stops with its host, and its <see cref="Hosting.ISshServerConnections"/> and <see cref="Hosting.ISshCarrierServer"/>, keyed services when a
	/// name is given.
	/// Calling it again with the same name adds nothing. Stopping accepts no further connection, waits for the open ones
	/// until the token of the stop is cancelled and then disconnects them.
	/// </para>
	/// <para>
	/// A server lets nobody log in until an authorization policy allows it: register one, such as the access policy of
	/// <c>AddAccessPolicy</c>. Correct credentials alone are not enough.
	/// </para>
	/// <para>
	/// What measures time, the built-in guards and limits among it, reads the <see cref="TimeProvider"/> of the
	/// container, and the system clock when none is registered. A plug-in that measures time takes it from there too.
	/// </para>
	/// </remarks>
	public static ISshServerBuilder AddSshServer(this IServiceCollection services, string? name = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ISshBuilder ssh = services.AddSsh(name);
		SshServerBuilder builder = new(ssh.Services, ssh.Name);

		if (!SshServerSetup.ForWriting(services).TryAddName(name))
		{
			return builder;
		}

		string optionsName = name ?? Options.DefaultName;
		services.AddOptions<SshServerOptions>(optionsName);
		services.AddOptions<SshServerDefenceOptions>(optionsName);
		services.AddOptions<SshServerSessionOptions>(optionsName);
		services.AddOptions<SshServerListenOptions>(optionsName);
		services.AddOptions<SshServerStartupOptions>(optionsName).ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshServerStartupOptions>, SshServerStartupCheck>());
		BuiltIn(builder, SshServerFeatureSeams.SERVER_OPTIONS, SshServerVerbs.OPTIONS_KEY);
		BuiltIn(builder, SshServerFeatureSeams.DEFENCE_OPTIONS, SshServerVerbs.OPTIONS_KEY);
		BuiltIn(builder, SshServerHandlerFeatureSeams.SESSION_OPTIONS, SshServerVerbs.OPTIONS_KEY);
		BuiltIn(builder, SshServerHandlerFeatureSeams.LISTEN_OPTIONS, SshServerVerbs.OPTIONS_KEY);

		foreach (string method in SshServerSettings.BuiltInMethods)
		{
			BuiltIn(builder, SshServerFeatureSeams.AUTHENTICATION_METHOD, method);
		}

		services.TryAddSingleton<ISshHelperProcessLauncher>(provider => new SshHelperProcessLauncher(provider));
		// The process of a logged-in account, which a server with operating system accounts has its programs run in.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<ISshHelperProcessRole, SshUserProcessRole>(
			static provider => new SshUserProcessRole(provider)));
		// Such a server is separated, whatever else is said.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<SshServerSeparationOptions>, SshAccountSeparation>(
			static provider => new SshAccountSeparation(provider)));

		// One service for a name, however it is asked for.
		ServiceKey key = new(name);
		services.AddKeyedSingleton(key, (provider, _) => new SshServerService(provider, name));
		services.AddSingleton<IHostedService>(provider => provider.GetRequiredKeyedService<SshServerService>(key));
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshServerConnections>(provider => provider.GetRequiredKeyedService<SshServerService>(key))
			: ServiceDescriptor.KeyedSingleton<ISshServerConnections>(name, (provider, _) => provider.GetRequiredKeyedService<SshServerService>(key)));
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshServerSessionOutput>(provider => provider.GetRequiredKeyedService<SshServerService>(key))
			: ServiceDescriptor.KeyedSingleton<ISshServerSessionOutput>(name, (provider, _) => provider.GetRequiredKeyedService<SshServerService>(key)));
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshServerControl>(provider => provider.GetRequiredKeyedService<SshServerService>(key))
			: ServiceDescriptor.KeyedSingleton<ISshServerControl>(name, (provider, _) => provider.GetRequiredKeyedService<SshServerService>(key)));
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshCarrierServer>(provider => provider.GetRequiredKeyedService<SshServerService>(key))
			: ServiceDescriptor.KeyedSingleton<ISshCarrierServer>(name, (provider, _) => provider.GetRequiredKeyedService<SshServerService>(key)));
		services.Add(name is null
			? ServiceDescriptor.Singleton<ISshCarrierRelay>(provider => provider.GetRequiredKeyedService<SshServerService>(key))
			: ServiceDescriptor.KeyedSingleton<ISshCarrierRelay>(name, (provider, _) => provider.GetRequiredKeyedService<SshServerService>(key)));

		return builder;
	}

	private static void BuiltIn(SshServerBuilder builder, string seam, string key) =>
		_ = builder.RecordFeature(seam, key, SshFeatureAction.Added, SshFeatureScope.Builder, SshServerVerbs.OWNER);

	private sealed record ServiceKey(string? Name);
}
