// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.TestKit;

/// <summary>
/// Has the server hosts of a test project run each connection in this program, where the run asks for it, so that the same
/// tests can run over one process and over two. The variable <c>GOLDBULL_SSH_TEST_AUTHORITY</c> asks with
/// <c>Remote</c>.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public static class SeparatedTestServers
{
	private const string PROGRAM = "GoldBull.Ssh.SeparationHost";

	/// <summary>Gets whether this run of the tests is over two processes.</summary>
	/// <value><see langword="false"/> where the variable is unset or says anything else.</value>
	public static bool Asked =>
		string.Equals(Environment.GetEnvironmentVariable("GOLDBULL_SSH_TEST_AUTHORITY"), "Remote", StringComparison.OrdinalIgnoreCase);

	/// <summary>Separates every server of the services, whatever the variable says.</summary>
	/// <param name="services">The services of the servers under test.</param>
	public static void Separate(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		// The tests run without root, so a network process keeps the identity of the test process.
		services.ConfigureAll<SshServerSeparationOptions>(static options => (options.Enabled, options.KeepsIdentity) = (true, true));

		// A listener in memory gives carriers that are no sockets, which code of this process then reads.
		services.ConfigureAll<SshServerOptions>(static options => options.PumpInProcessCarriers = true);

		// Last, so that a test which names a program of its own keeps it.
		services.AddOptions<SshServerSeparationOptions>().PostConfigure<IServiceProvider>(static (options, provider) =>
			options.Command ??= new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? PROGRAM + ".exe" : PROGRAM), [])
			{
				Suffix = ChildRegistration.Of(provider),
			});
	}

	/// <summary>Separates every server of the services where the run asks for it.</summary>
	/// <param name="services">The services of the servers under test.</param>
	public static void SeparateWhenAsked(IServiceCollection services)
	{
		if (Asked)
		{
			Separate(services);
		}
	}
}
