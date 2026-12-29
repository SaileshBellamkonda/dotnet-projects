// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Takes the address and scheme of the sender from the headers of the proxies the settings name, and of no other.</summary>
internal static class ForwardedProxies
{
	public static IApplicationBuilder UseNamedProxies(this IApplicationBuilder app, IConfiguration configuration)
	{
		IConfigurationSection section = configuration.GetSection($"{HostSettings.SECTION}:ForwardedHeaders");
		string[] proxies = section.GetSection("KnownProxies").Get<string[]>() ?? [];
		string[] networks = section.GetSection("KnownNetworks").Get<string[]>() ?? [];
		if (proxies.Length == 0 && networks.Length == 0)
		{
			return app;
		}

		ForwardedHeadersOptions options = new() { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };

		// The defaults trust loopback, which is not a proxy the settings name.
		options.KnownProxies.Clear();
		options.KnownIPNetworks.Clear();
		foreach (string proxy in proxies)
		{
			options.KnownProxies.Add(IPAddress.Parse(proxy));
		}

		foreach (string network in networks)
		{
			options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
		}

		return app.UseForwardedHeaders(options);
	}
}
