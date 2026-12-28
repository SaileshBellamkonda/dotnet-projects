// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A separated server as root that listens on a feed, and the programs of the front end.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal static class FrontEndServer
{
	public const string FRONT = "goldbull-front";

	public static string Program => Path.Combine(AppContext.BaseDirectory, "probe-aot", "GoldBull.Ssh.FrontEndHost");

	public static Task<ServerHost> StartAsync(string feed, MemoryKeyStore keys, CancellationToken cancellationToken, string account = FRONT) =>
		ServerHost.StartAsync(cancellationToken, builder =>
		{
			builder.WithKeys(keys);
			_ = builder.Services.PostConfigure<SshServerSeparationOptions>(static options =>
			{
				options.Enabled = true;
				options.KeepsIdentity = false;
				options.Command = new SshNetworkCommand(RootSupport.HostPath, []);
			});
			builder.UseListener(
				ServerHost.OWNER,
				new SshFrontEndFeedListenerFactory(new SshFrontEndFeedOptions { SocketPath = feed, FrontEndAccount = account }));
		});

	/// <summary>Gets the words that have setpriv(1) run a program as an account.</summary>
	public static string[] As(string account) => ["--reuid=" + account, "--regid=" + account, "--clear-groups", "--"];

	/// <summary>Has the front end program open the feed, as an account or as root, and gets what became of that.</summary>
	public static Task<int> ConnectAsync(string? account, string feed, CancellationToken cancellationToken) =>
		account is null
			? RootSupport.RunAsync(Program, ["connect", feed], cancellationToken)
			: RootSupport.RunAsync("setpriv", [.. As(account), Program, "connect", feed], cancellationToken);
}
