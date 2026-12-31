// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What the start-up check of a server hangs on.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options factory makes it.")]
internal sealed class SshServerStartupOptions;

/// <summary>Fails the start of a server whose settings cannot serve a connection.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshServerStartupCheck(SshServerSetup setup, IServiceProvider provider) : IValidateOptions<SshServerStartupOptions>
{
	public ValidateOptionsResult Validate(string? name, SshServerStartupOptions options)
	{
		string optionsName = name ?? Options.DefaultName;
		string? server = optionsName == Options.DefaultName ? null : optionsName;
		List<string> failures = [];
		CheckLimits(provider.GetRequiredService<IOptionsMonitor<SshLimits>>().Get(optionsName), failures);
		CheckListen(provider.GetRequiredService<IOptionsMonitor<SshServerListenOptions>>().Get(optionsName), failures);
		CheckDefence(provider.GetRequiredService<IOptionsMonitor<SshServerDefenceOptions>>().Get(optionsName), failures);
		CheckSession(
			provider.GetRequiredService<IOptionsMonitor<SshServerSessionOptions>>().Get(optionsName),
			provider.GetRequiredService<IOptionsMonitor<SshServerOptions>>().Get(optionsName),
			failures);
		CheckMethods(server, failures);
		CheckSeparation(provider.GetRequiredService<IOptionsMonitor<SshServerSeparationOptions>>().Get(optionsName), failures);
		CheckHandlerNames(server, failures);
		// Made here, in the process that serves: a network process has no start-up check and so never makes one.
		provider.GetRequiredService<SshServerMiddlewarePipelines>().Check(server, failures);

		CheckHostKeys(server, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// Never served in the server's process instead: a server that cannot be separated does not start.
	private static void CheckSeparation(SshServerSeparationOptions separation, List<string> failures)
	{
		if (!separation.Enabled)
		{
			return;
		}

		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			failures.Add("A separated server runs on Linux and Windows.");
		}

		Require(IsTime(separation.StartTimeout), nameof(SshServerSeparationOptions) + "." + nameof(separation.StartTimeout), failures);

		if (OperatingSystem.IsLinux() && !separation.KeepsIdentity)
		{
			failures.AddRange(SshLinuxPreconditions.Check(separation));
		}

		if (OperatingSystem.IsWindows() && !separation.KeepsIdentity)
		{
			failures.AddRange(SshWindowsPreconditions.Check(separation));
		}
	}

	// A method that proves the server itself needs no key (RFC 4462 section 5). The transport checks the same again.
	private void CheckHostKeys(string? server, List<string> failures)
	{
		if (setup.Count(server, SshServerHandlerFeatureSeams.HOST_KEY) > 0)
		{
			return;
		}

		ISshRegistry registry = server is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(server);

		if (!registry.KeyExchanges.Any(static method =>
			method.ServerProof == SshServerProof.Method && method.RequiredHostKeyCapabilities == SshHostKeyCapabilities.None))
		{
			failures.Add(Problem(
				SshServerHandlerFeatureSeams.HOST_KEY,
				"No host key is registered, and no registered key exchange method runs without one."));
		}
	}

	private static string Problem(string seam, string text) => $"SSH server problem on the seam '{seam}': {text}";

	private static void Require(bool usable, string setting, List<string> failures)
	{
		if (!usable)
		{
			failures.Add(string.Create(CultureInfo.InvariantCulture, $"The setting {setting} is out of range."));
		}
	}

	// A timer takes up to this many milliseconds.
	private static bool IsTime(TimeSpan time) => time > TimeSpan.Zero && time.TotalMilliseconds <= uint.MaxValue - 1;

	private static void CheckLimits(SshLimits limits, List<string> failures)
	{
		Require(limits.MaximumPacketLength >= 35000, nameof(limits.MaximumPacketLength), failures);
		Require(limits.MaximumHandshakeMemory > 0, nameof(limits.MaximumHandshakeMemory), failures);
		Require(limits.MaximumChannels > 0, nameof(limits.MaximumChannels), failures);
		Require(limits.MaximumPendingChannelOpens > 0, nameof(limits.MaximumPendingChannelOpens), failures);
		Require(limits.MaximumPendingGlobalRequests > 0, nameof(limits.MaximumPendingGlobalRequests), failures);
		Require(limits.MaximumPendingChannelRequests > 0, nameof(limits.MaximumPendingChannelRequests), failures);
		Require(limits.MaximumPendingRequestBytes > 0, nameof(limits.MaximumPendingRequestBytes), failures);
		Require(limits.MaximumQueuedReplies > 0, nameof(limits.MaximumQueuedReplies), failures);
		Require(limits.MaximumChannelEnvironmentVariables > 0, nameof(limits.MaximumChannelEnvironmentVariables), failures);
		Require(limits.MaximumBufferedBytes > 0, nameof(limits.MaximumBufferedBytes), failures);
		Require(limits.DefaultWindowSize > 0, nameof(limits.DefaultWindowSize), failures);
		Require(limits.DefaultMaximumChannelPacketSize > 0, nameof(limits.DefaultMaximumChannelPacketSize), failures);
		Require(limits.MaximumAuthenticationAttempts > 0, nameof(limits.MaximumAuthenticationAttempts), failures);
		Require(limits.MaximumPublicKeyQueries > 0, nameof(limits.MaximumPublicKeyQueries), failures);
		Require(IsTime(limits.HandshakeTimeout), nameof(limits.HandshakeTimeout), failures);
		Require(IsTime(limits.AuthenticationTimeout), nameof(limits.AuthenticationTimeout), failures);
		Require(limits.ConnectionIdleTimeout is not TimeSpan connection || IsTime(connection), nameof(limits.ConnectionIdleTimeout), failures);
		Require(limits.ChannelIdleTimeout is not TimeSpan channel || IsTime(channel), nameof(limits.ChannelIdleTimeout), failures);
		Require(limits.MaximumForwardingChannels > 0, nameof(limits.MaximumForwardingChannels), failures);
		Require(limits.ForwardingIdleTimeout is not TimeSpan forwarded || IsTime(forwarded), nameof(limits.ForwardingIdleTimeout), failures);
	}

	private static void CheckListen(SshServerListenOptions listen, List<string> failures)
	{
		Require(listen.Port is >= IPEndPoint.MinPort and <= IPEndPoint.MaxPort, nameof(SshServerListenOptions) + "." + nameof(listen.Port), failures);
		Require(listen.Addresses.All(static address => IPAddress.TryParse(address, out _)), nameof(SshServerListenOptions) + "." + nameof(listen.Addresses), failures);
	}

	private static void CheckDefence(SshServerDefenceOptions defence, List<string> failures)
	{
		Require(defence.MaximumNewConnectionsPerSecond > 0, nameof(defence.MaximumNewConnectionsPerSecond), failures);
		Require(defence.MaximumNewConnectionsPerSecondPerSource > 0, nameof(defence.MaximumNewConnectionsPerSecondPerSource), failures);
		Require(defence.MaximumUnauthenticatedConnections > 0, nameof(defence.MaximumUnauthenticatedConnections), failures);
		Require(defence.MaximumUnauthenticatedPerSource > 0, nameof(defence.MaximumUnauthenticatedPerSource), failures);
		Require(defence.IPv6SourcePrefixLength is > 0 and <= 128, nameof(defence.IPv6SourcePrefixLength), failures);
		Require(defence.LockoutFailures > 0, nameof(defence.LockoutFailures), failures);
		Require(defence.LockoutWindow > TimeSpan.Zero, nameof(defence.LockoutWindow), failures);
		Require(defence.LockoutDuration > TimeSpan.Zero, nameof(defence.LockoutDuration), failures);
		Require(defence.AccountFailureThreshold > 0, nameof(defence.AccountFailureThreshold), failures);
		Require(defence.AccountDelay >= TimeSpan.Zero, nameof(defence.AccountDelay), failures);
		Require(defence.MaximumTrackedEntries > 0, nameof(defence.MaximumTrackedEntries), failures);
		CheckNetworks(nameof(defence.AllowedNetworks), defence.AllowedNetworks, failures);
		CheckNetworks(nameof(defence.DeniedNetworks), defence.DeniedNetworks, failures);
	}

	// A list that is silently shorter than it was written would let in what was to be kept out.
	private static void CheckNetworks(string setting, IList<string> networks, List<string> failures) =>
		failures.AddRange(networks
			.Where(static network => !SshAddressLists.TryParse(network, out _))
			.Select(network => string.Create(CultureInfo.InvariantCulture, $"The setting {setting} has '{network}', which is not a network in CIDR form.")));

	private static void CheckSession(SshServerSessionOptions session, SshServerOptions server, List<string> failures)
	{
		Require(session.MaximumEnvironmentVariables >= 0, nameof(session.MaximumEnvironmentVariables), failures);
		Require(session.MaximumEnvironmentValueLength >= 0, nameof(session.MaximumEnvironmentValueLength), failures);
		Require(session.MaximumTerminalTypeLength > 0, nameof(session.MaximumTerminalTypeLength), failures);
		Require(server.InteractiveFailureDelay == TimeSpan.Zero || IsTime(server.InteractiveFailureDelay), nameof(server.InteractiveFailureDelay), failures);
		Require(IsTime(server.ApprovalTimeout), nameof(server.ApprovalTimeout), failures);
		Require(IsTime(server.MiddlewareTimeLimit), nameof(server.MiddlewareTimeLimit), failures);
	}

	private static void CheckNames(string seam, IEnumerable<string> names, List<string> failures) =>
		failures.AddRange(names
			.GroupBy(static name => name, StringComparer.Ordinal)
			.Where(static same => same.Count() > 1)
			.Select(same => Problem(seam, $"Two are registered for '{same.Key}'.")));

	// A connection takes one handler for a name, so a second one would end every connection once it has authenticated.
	private void CheckHandlerNames(string? server, List<string> failures)
	{
		CheckNames(
			SshFeatureSeams.CHANNEL_HANDLER,
			SshServerSettings.Serving<ISshChannelHandler>(provider, server).Select(static handler => handler.ChannelType),
			failures);
		CheckNames(
			SshFeatureSeams.CHANNEL_REQUEST_HANDLER,
			SshServerSettings.Serving<ISshChannelRequestHandler>(provider, server).Select(static handler => $"{handler.ChannelType} {handler.RequestName}"),
			failures);
		CheckNames(
			SshFeatureSeams.GLOBAL_REQUEST_HANDLER,
			SshServerSettings.Serving<ISshGlobalRequestHandler>(provider, server).Select(static handler => handler.RequestName),
			failures);
		CheckNames(
			SshFeatureSeams.SUBSYSTEM,
			SshServerSettings.Serving<ISshSubsystem>(provider, server).Select(static subsystem => subsystem.Name),
			failures);
	}

	// A factory adds a method under a name, which the method it makes has to have.
	private void CheckMethods(string? server, List<string> failures)
	{
		foreach ((string key, ISshServerAuthenticationMethod method) in
			setup.Items<ISshServerAuthenticationMethod>(provider, server, SshServerFeatureSeams.AUTHENTICATION_METHOD))
		{
			if (method.Name != key)
			{
				failures.Add(Problem(
					SshServerFeatureSeams.AUTHENTICATION_METHOD,
					$"The factory of '{key}' made a method of another name."));
			}
		}
	}
}
