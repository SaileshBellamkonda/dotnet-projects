// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>What a server with operating system accounts may register.</summary>
/// <remarks>
/// <para>
/// What does its own work on behalf of a client runs in the server's process or the network process, as the server or as
/// the service account. With accounts only what does it through the session of the user is taken. The server holds its
/// own registrations to this, and each network process its own, which can differ.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshAccountWork
{
	/// <summary>Refuses registrations that would not work as the user.</summary>
	/// <param name="provider">The services of the server or of its network process.</param>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <exception cref="InvalidOperationException">Thrown for a registration without <see cref="ISshUserScoped"/>.</exception>
	public static void Require(IServiceProvider provider, string? serverName)
	{
		IEnumerable<object> work =
		[
			.. SshServerSettings.Serving<ISshChannelHandler>(provider, serverName),
			.. SshServerSettings.Serving<ISshChannelRequestHandler>(provider, serverName),
			.. SshServerSettings.Serving<ISshGlobalRequestHandler>(provider, serverName),
			.. SshServerSettings.Serving<ISshSubsystem>(provider, serverName),
			.. SshServerSettings.Serving<ISshForwardingConnector>(provider, serverName),
			.. SshServerSettings.Serving<ISshForwardingListenerFactory>(provider, serverName),
		];

		if (provider.GetKeyedServices<ISshAccountService>(serverName).Select(service => service.FindProblem(provider)).FirstOrDefault(static found => found is not null) is { } problem)
		{
			throw new InvalidOperationException(problem);
		}

		if (work.FirstOrDefault(static item => item is not ISshUserScoped) is { } other)
		{
			throw new InvalidOperationException(
				$"A server with operating system accounts cannot use {other.GetType().Name}: it would work as the server, not as the user.");
		}
	}
}
