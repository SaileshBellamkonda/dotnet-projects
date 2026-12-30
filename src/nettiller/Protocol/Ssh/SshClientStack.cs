// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Registry;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The services of the SSH client of one credential domain.
/// </summary>
/// <param name="Client">Connects and authenticates.</param>
/// <param name="Sessions">Starts the interactive shell.</param>
/// <param name="Registry">The algorithms and key types of the client, those an application added among them.</param>
/// <param name="TimeProvider">The clock of the container, which the client itself measures with.</param>
/// <remarks>
/// Every credential domain has a client of its own name, so an algorithm or a setting that an application adds to one domain reaches no other domain and no client of the application itself.
/// </remarks>
internal sealed record SshClientStack(ISshClient Client, ISshSessionClient Sessions, ISshRegistry Registry, TimeProvider TimeProvider)
{
	/// <summary>Gets the name the client of a credential domain is registered under.</summary>
	/// <param name="domain">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The name.</returns>
	internal static string NameFor(string? domain) =>
		domain is null ? NetTillerSshBuilderExtensions.OWNER : $"{NetTillerSshBuilderExtensions.OWNER}:{domain}";

	/// <summary>Registers the client of a credential domain.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="domain">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The builder of the client. Registering the same domain again adds nothing.</returns>
	/// <remarks>
	/// The description of a disconnect message is kept out of the log of the client (<see cref="SshPeerDescriptionFilter"/>), for the jump host too, which the same client connects. The connection timeout of a request decides how long a connect may take, so the limits of the library on the handshake and on the authentication are off. An application can set them again through the
	/// builder, which then applies whichever is shorter.
	/// </remarks>
	internal static ISshClientBuilder Register(IServiceCollection services, string? domain)
	{
		ArgumentNullException.ThrowIfNull(services);

		string name = NameFor(domain);
		bool registered = services.Any(service => service.IsKeyedService && service.ServiceType == typeof(ISshClient) && Equals(service.ServiceKey, name));
		ISshClientBuilder builder = services.AddSshClient(name);
		_ = builder.ConfigureObservability(static observability =>
			observability.AddPeerTextFilter(NetTillerSshBuilderExtensions.OWNER, SshPeerDescriptionFilter.NAME, SshPeerDescriptionFilter.Instance));
		if (!registered)
		{
			_ = services.Configure<SshLimits>(
				name,
				static limits =>
				{
					limits.HandshakeTimeout = Timeout.InfiniteTimeSpan;
					limits.AuthenticationTimeout = Timeout.InfiniteTimeSpan;
				});
		}

		return builder;
	}

	/// <summary>Gets the client of a credential domain from a container.</summary>
	/// <param name="provider">The services.</param>
	/// <param name="domain">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The services of the client.</returns>
	internal static SshClientStack Resolve(IServiceProvider provider, string? domain)
	{
		ArgumentNullException.ThrowIfNull(provider);

		string name = NameFor(domain);
		return new SshClientStack(
			provider.GetRequiredKeyedService<ISshClient>(name),
			provider.GetRequiredKeyedService<ISshSessionClient>(name),
			provider.GetRequiredKeyedService<ISshRegistry>(name),
			provider.GetService<TimeProvider>() ?? TimeProvider.System);
	}
}
