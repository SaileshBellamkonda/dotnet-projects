// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Adds agent forwarding to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 7 and 10.
/// </para>
/// </remarks>
public static class SshAgentForwardingBuilderExtensions
{
	/// <summary>
	/// Adds agent forwarding: a server announces it, answers the requests for it, makes an endpoint for the programs of
	/// the session and gives them its address as <c>SSH_AUTH_SOCK</c>, and a client serves the agent channels of the
	/// sessions that asked for it.
	/// </summary>
	/// <remarks>
	/// A client and a server of one name each have their own settings. Settings bound under the name of the builder
	/// alone reach neither.
	/// Nothing is forwarded by this alone. A server refuses every request unless a forwarding policy allows it to listen
	/// for the protocol <see cref="SshAgentListenerFactory.PROTOCOL_NAME"/>, and a client asks only when the caller does
	/// so for a session.
	/// </remarks>
	/// <param name="scope">The forwarding scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="scope"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="owner"/> is empty or white space.</exception>
	public static ISshForwardingBuilder AddAgentForwarding(this ISshForwardingBuilder scope, string owner, Action<SshAgentForwardingOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		if (scope.Role != SshBuilderRole.Client)
		{
			AddServerSide(scope, owner, scope.Name, AddSettings(scope, "server", configure));
		}

		if (scope.Role != SshBuilderRole.Server)
		{
			AddClientSide(scope, owner, AddSettings(scope, "client", configure));
		}

		return scope;
	}

	// The settings of one name would let a client and a server of that name change what each other forwards.
	private static string AddSettings(ISshForwardingBuilder scope, string side, Action<SshAgentForwardingOptions>? configure)
	{
		string settingsName = $"{scope.Name ?? Options.DefaultName}#{side}";
		OptionsBuilder<SshAgentForwardingOptions> options = scope.Services.AddOptions<SshAgentForwardingOptions>(settingsName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		return settingsName;
	}

	private static void AddServerSide(ISshForwardingBuilder scope, string owner, string? builderName, string optionsName)
	{
		scope.AddForwardingListenerFactory(
			owner,
			SshAgentListenerFactory.PROTOCOL_NAME,
			provider => new SshAgentListenerFactory(provider.GetRequiredService<IOptionsMonitor<SshAgentForwardingOptions>>().Get(optionsName)));
		scope.ConfigureTransport(transport => transport.AddExtension(owner, new SshAgentAnnouncement()));

		// The verb that adds a source is one of the server library, which a client does not have: the service is enough.
		scope.Services.TryAddEnumerable(ServiceDescriptor.KeyedSingleton<ISshSessionEnvironmentSource, SshAgentEnvironmentSource>(builderName));
		// For a server with operating system accounts, which makes the endpoint itself.
		AddAccountSide(SshAgentForwardingNames.REQUEST, SshAgentForwardingNames.CHANNEL);
		AddAccountSide(SshAgentForwardingNames.VENDOR_REQUEST, SshAgentForwardingNames.VENDOR_CHANNEL);
		scope.ConfigureChannels(channels =>
		{
			Add(SshAgentForwardingNames.REQUEST, SshAgentForwardingNames.CHANNEL);
			Add(SshAgentForwardingNames.VENDOR_REQUEST, SshAgentForwardingNames.VENDOR_CHANNEL);

			void Add(string requestName, string channelType) => channels.AddChannelRequestHandler(
				owner,
				SshAgentForwardingNames.SESSION,
				requestName,
				provider => new SshAgentRequestHandler(requestName, channelType, provider, builderName, optionsName));
		});

		void AddAccountSide(string requestName, string channelType) => scope.Services.AddKeyedSingleton<ISshAccountForwarding>(
			builderName,
			(provider, _) => new SshAgentAccountForwarding(
				requestName,
				channelType,
				provider.GetRequiredService<IOptionsMonitor<SshAgentForwardingOptions>>().Get(optionsName)));
	}

	private static void AddClientSide(ISshForwardingBuilder scope, string owner, string optionsName) =>
		scope.ConfigureChannels(channels =>
		{
			Add(SshAgentForwardingNames.CHANNEL);
			Add(SshAgentForwardingNames.VENDOR_CHANNEL);

			void Add(string channelType) => channels.AddChannelHandler(
				owner,
				channelType,
				provider => new SshAgentChannelHandler(
					channelType,
					provider.GetRequiredService<IOptionsMonitor<SshAgentForwardingOptions>>(),
					optionsName,
					provider.GetService<TimeProvider>() ?? TimeProvider.System,
					(ILogger?)provider.GetService<ILogger<SshAgentListenerFactory>>() ?? NullLogger.Instance));
		});
}
