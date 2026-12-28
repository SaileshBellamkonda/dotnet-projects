// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Adds X11 forwarding to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public static class SshX11ForwardingBuilderExtensions
{
	/// <summary>
	/// Adds X11 forwarding: a server answers <c>x11-req</c> and listens for X programs, and a client serves the
	/// <c>x11</c> channels of the sessions that asked for it.
	/// </summary>
	/// <remarks>
	/// Nothing is forwarded by this alone. A server refuses every request unless a forwarding policy allows it to
	/// listen for the protocol <see cref="SshX11ListenerFactory.PROTOCOL_NAME"/>, and a client asks for a display only
	/// when the caller enables it on a session.
	/// </remarks>
	/// <param name="scope">The forwarding scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	public static ISshForwardingBuilder AddX11Forwarding(this ISshForwardingBuilder scope, string owner, Action<SshX11ForwardingOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string? builderName = scope.Name;
		string optionsName = builderName ?? Options.DefaultName;
		OptionsBuilder<SshX11ForwardingOptions> options = scope.Services.AddOptions<SshX11ForwardingOptions>(optionsName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		if (scope.Role != SshBuilderRole.Client)
		{
			AddServerSide(scope, owner, builderName, optionsName);
		}

		// One handler for every role: it refuses on a server and where nothing was asked for.
		scope.ConfigureChannels(channels => channels.AddChannelHandler(
			owner,
			SshX11Names.CHANNEL,
			provider => new SshX11ChannelHandler(
				provider.GetRequiredService<IOptionsMonitor<SshLimits>>(),
				optionsName,
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				Logger(provider))));

		return scope;
	}

	private static void AddServerSide(ISshForwardingBuilder scope, string owner, string? builderName, string optionsName)
	{
		scope.AddForwardingListenerFactory(
			owner,
			SshX11ListenerFactory.PROTOCOL_NAME,
			provider => new SshX11ListenerFactory(provider.GetRequiredService<IOptionsMonitor<SshX11ForwardingOptions>>().Get(optionsName)));

		// The verb that adds a source is one of the server library, which a client does not have: the service is enough.
		scope.Services.TryAddEnumerable(ServiceDescriptor.KeyedSingleton<ISshSessionEnvironmentSource, SshX11EnvironmentSource>(builderName));
		// For a server with operating system accounts, which makes the endpoint itself.
		_ = scope.Services.AddKeyedSingleton<ISshAccountForwarding>(
			builderName,
			(provider, _) => new SshX11AccountForwarding(
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetRequiredService<IOptionsMonitor<SshX11ForwardingOptions>>().Get(optionsName)));
		scope.ConfigureChannels(channels => channels.AddChannelRequestHandler(
			owner,
			SshChannelTypes.SESSION,
			SshX11Names.REQUEST,
			provider => new SshX11RequestHandler(provider, builderName, provider.GetService<TimeProvider>() ?? TimeProvider.System, Logger(provider))));
	}

	private static ILogger? Logger(IServiceProvider provider) =>
		provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.Tunnels.X11");
}
