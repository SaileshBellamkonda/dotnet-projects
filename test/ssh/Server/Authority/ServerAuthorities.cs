// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>Which authority a server under test decides with.</summary>
internal enum ServerAuthorityKind
{
	/// <summary>The authority in the server's own process.</summary>
	InProcess,

	/// <summary>A network process of its own for each connection, which asks the server's process.</summary>
	Remote,
}

/// <summary>
/// Gives the server hosts of the tests the authority the run asks for, so the same tests can run over each. The variable
/// <c>GOLDBULL_SSH_TEST_AUTHORITY</c> names it; unset is the in-process one.
/// </summary>
internal static class ServerAuthorities
{
	private const string CHILD = "GoldBull.Ssh.SeparationHost";

	/// <summary>Gets the kind this run of the tests is over.</summary>
	/// <exception cref="ArgumentException">Thrown when the variable names no kind.</exception>
	public static ServerAuthorityKind UnderTest =>
		Environment.GetEnvironmentVariable("GOLDBULL_SSH_TEST_AUTHORITY") is { Length: > 0 } named
			? Enum.Parse<ServerAuthorityKind>(named, ignoreCase: true)
			: ServerAuthorityKind.InProcess;

	/// <summary>Registers the factory of a kind.</summary>
	public static void Add(IServiceCollection services, ServerAuthorityKind kind)
	{
		if (kind is not (ServerAuthorityKind.InProcess or ServerAuthorityKind.Remote))
		{
			throw new ArgumentOutOfRangeException(nameof(kind), kind, message: null);
		}

		if (kind == ServerAuthorityKind.Remote)
		{
			RemoteExclusions.SkipTheRunningTest();
		}

		// In both kinds this is what decides; a separated server asks it from its own process.
		services.AddSingleton<ISshServerAuthorityFactory>(new SshInProcessAuthorityFactory());

		if (kind == ServerAuthorityKind.Remote)
		{
			Separate(services);
		}
	}

	private static void Separate(IServiceCollection services)
	{
		// The tests run without root, so a network process keeps the identity of the test process.
		services.Configure<SshServerSeparationOptions>(static options => (options.Enabled, options.KeepsIdentity) = (true, true));

		// The tests' listener is in memory, so its carriers are read by code of the test process.
		services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);

		// Last, so that a test which names a program of its own keeps it.
		services.AddOptions<SshServerSeparationOptions>().PostConfigure<IServiceProvider>(static (options, provider) =>
			options.Command ??= new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, CHILD), [])
			{
				Suffix = ChildRegistration.Of(provider),
			});
	}
}
