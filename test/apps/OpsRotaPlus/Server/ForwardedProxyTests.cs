// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Apps.OpsRotaPlus.Server.Internal;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Whose forwarded headers the service believes. The rate limits count by the address they give.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
public sealed class ForwardedProxyTests
{
	private const string SENDER = "203.0.113.7";

	[Theory]
	[InlineData("KnownProxies", "10.0.0.1", "10.0.0.1")]
	[InlineData("KnownProxies", "127.0.0.1", "127.0.0.1")]
	[InlineData("KnownNetworks", "10.0.0.0/8", "10.1.2.3")]
	public async Task ANamedProxy_GivesTheAddressAndTheScheme(string setting, string named, string peer)
	{
		HttpContext context = await SendThroughAsync(peer, ($"OpsRotaPlus:ForwardedHeaders:{setting}:0", named));

		Assert.Equal((IPAddress.Parse(SENDER), "https"), (context.Connection.RemoteIpAddress, context.Request.Scheme));
	}

	// The framework trusts loopback on its own, and a process on the same machine is not the proxy that was named.
	[Theory]
	[InlineData("KnownProxies", "10.0.0.1", "127.0.0.1")]
	[InlineData("KnownProxies", "10.0.0.1", "::1")]
	[InlineData("KnownNetworks", "10.0.0.0/8", "127.0.0.1")]
	[InlineData("KnownNetworks", "10.0.0.0/8", "::1")]
	public async Task APeerThatIsNotNamed_IsNotBelieved_EvenOnLoopback(string setting, string named, string peer)
	{
		HttpContext context = await SendThroughAsync(peer, ($"OpsRotaPlus:ForwardedHeaders:{setting}:0", named));

		Assert.Equal((IPAddress.Parse(peer), "http"), (context.Connection.RemoteIpAddress, context.Request.Scheme));
	}

	[Fact]
	public async Task WithoutANamedProxy_NoHeaderIsRead()
	{
		HttpContext context = await SendThroughAsync("127.0.0.1");

		Assert.Equal((IPAddress.Loopback, "http"), (context.Connection.RemoteIpAddress, context.Request.Scheme));
	}

	private static async Task<HttpContext> SendThroughAsync(string peer, params (string Key, string Value)[] settings)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(settings.ToDictionary(static setting => setting.Key, static setting => (string?)setting.Value, StringComparer.Ordinal))
			.Build();
		await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
		ApplicationBuilder app = new(services);
		app.UseNamedProxies(configuration);
		app.Run(static _ => Task.CompletedTask);

		DefaultHttpContext context = new() { RequestServices = services };
		context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
		context.Request.Scheme = "http";
		context.Request.Headers["X-Forwarded-For"] = SENDER;
		context.Request.Headers["X-Forwarded-Proto"] = "https";
		await app.Build()(context);
		return context;
	}
}
