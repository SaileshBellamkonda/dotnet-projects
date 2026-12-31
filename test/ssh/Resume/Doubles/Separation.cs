// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume.Doubles;

/// <summary>
/// Runs a server under test with its network side in a process of its own where the run asks for that: the variable
/// <c>GOLDBULL_SSH_TEST_AUTHORITY</c> is <c>Remote</c>.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class Separation
{
	private const string CHILD = "GoldBull.Ssh.SeparationHost";

	// What a separated server does not give, each with why.
	private static readonly Dictionary<string, string> Excluded = new(StringComparer.Ordinal)
	{
		["NamesOfTheFeature_HaveThePrivateForm"] =
			"The test looks at the extensions a program's connection was sent, which the monitor's connection does not carry.",
		["Secrets_AreLongDifferentAndNeverInTheClear"] =
			"The monitor limits how fast one connection opens sessions, and the test opens a thousand at once.",
	};

	public static bool Asked =>
		string.Equals(Environment.GetEnvironmentVariable("GOLDBULL_SSH_TEST_AUTHORITY"), "Remote", StringComparison.OrdinalIgnoreCase);

	public static void Add(IServiceCollection services)
	{
		if (TestContext.Current.TestCase?.TestMethodName is { } method && Excluded.TryGetValue(method, out string? reason))
		{
			Assert.Skip(reason);
		}

		services.AddSingleton<ISshServerAuthorityFactory>(new SshInProcessAuthorityFactory());

		// The tests run without root, so a network process keeps the identity of the test process.
		services.Configure<SshServerSeparationOptions>(static options => (options.Enabled, options.KeepsIdentity) = (true, true));
		services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
		services.AddOptions<SshServerSeparationOptions>().PostConfigure<IServiceProvider>(static (options, provider) =>
			options.Command ??= new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? CHILD + ".exe" : CHILD), [])
			{
				Suffix = Registered(provider),
			});
	}

	// What the server under test registered beside the library's own, as the arguments its network process takes to
	// register the same.
	private static IReadOnlyList<string> Registered(IServiceProvider provider)
	{
		ServiceCollection services = new();
		services.AddSshServer();
		using ServiceProvider plain = services.BuildServiceProvider();
		IReadOnlyList<string> own = Lines(plain);
		IReadOnlyList<string> served = Lines(provider);

		return
		[
			// These servers always forward TCP, which the manifest does not name.
			"--forwarding",
			.. served.Except(own, StringComparer.Ordinal).Select(static line => "--with=" + line),
			.. own.Except(served, StringComparer.Ordinal).Select(static line => "--without=" + line),
		];
	}

	private static IReadOnlyList<string> Lines(IServiceProvider provider) =>
	[
		.. SshServerManifest.Of(provider, name: null),
		.. SshServerSettings.Serving<ISshChannelRequestHandler>(provider, name: null)
			.Select(static item => $"request {item.ChannelType} {item.RequestName}"),
		.. SshServerSettings.Serving<ISshGlobalRequestHandler>(provider, name: null).Select(static item => "global " + item.RequestName),
	];
}
