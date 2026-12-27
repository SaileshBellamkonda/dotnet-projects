// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.TestKit;

/// <summary>
/// Tells the child host what the server under test registered beside the library's own, as a server program's network
/// process registers the same. A delegate cannot reach another process, so the names go as arguments.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class ChildRegistration
{
	public const string WITH = "--with=";
	public const string WITHOUT = "--without=";

	public static IReadOnlyList<string> Of(IServiceProvider provider)
	{
		ServiceCollection services = new();
		services.AddSshServer();
		using ServiceProvider plain = services.BuildServiceProvider();
		IReadOnlyList<string> own = Lines(plain);
		IReadOnlyList<string> served = Lines(provider);

		return
		[
			.. served.Except(own, StringComparer.Ordinal).Select(static line => WITH + line),
			.. own.Except(served, StringComparer.Ordinal).Select(static line => WITHOUT + line),
			.. Forwarding(provider),
		];
	}

	// The network process needs the codec of a forwarding to read its requests, which the manifest does not name.
	private static IEnumerable<string> Forwarding(IServiceProvider provider) =>
		SshServerSettings.Serving<ISshForwardingProtocol>(provider, name: null).Any(static protocol => protocol.Name == "tcpip")
			? ["--forwarding"]
			: [];

	// The names of the manifest, and of the request handlers, which the manifest does not hold.
	private static IReadOnlyList<string> Lines(IServiceProvider provider) =>
	[
		.. SshServerManifest.Of(provider, name: null),
		.. SshServerSettings.Serving<ISshChannelRequestHandler>(provider, name: null)
			.Select(static item => $"request {item.ChannelType} {item.RequestName}"),
		.. SshServerSettings.Serving<ISshGlobalRequestHandler>(provider, name: null).Select(static item => "global " + item.RequestName),
	];
}
