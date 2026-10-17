// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ui.Shell.Server.Proxy;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The part of the path base that the forwarded headers supplied, as the host records it for the API forwarder.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host owns what is created here.")]
public sealed class UiForwardedPrefixTests
{
	[Theory]
	[InlineData("127.0.0.1", "/app001", "/app001")]
	[InlineData("127.0.0.1", null, "")]
	[InlineData("127.0.0.1", "/outer, /inner", "/inner")]
	[InlineData("127.0.0.1", "not-a-prefix", "")]
	[InlineData("192.0.2.7", "/app001", "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRecordedPrefix_IsWhatATrustedHeaderSupplied(string sender, string? header, string expected)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(expected);

		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Authentication:Mode", "Development")]);
		builder.AddUiShellServer();
		await using WebApplication app = builder.Build();
		app.Run(static context => context.Response.WriteAsync(context.Features.Get<UiForwardedPrefix>()?.Prefix.Value ?? "absent"));
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/x";
				request.Connection.RemoteIpAddress = IPAddress.Parse(sender);

				if (header is not null)
				{
					request.Request.Headers["X-Forwarded-Prefix"] = header;
				}
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using StreamReader reader = new(context.Response.Body);

		string seen = await reader.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected.Length == 0 ? string.Empty : expected, seen == "absent" ? string.Empty : seen);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutATrustedSender_NothingIsRecorded()
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection(
		[
			new KeyValuePair<string, string?>("Authentication:Mode", "Development"),
			new KeyValuePair<string, string?>("Ui:Proxy:TrustLoopback", "false"),
		]);
		builder.AddUiShellServer();
		await using WebApplication app = builder.Build();
		app.Run(static context => context.Response.WriteAsync(context.Features.Get<UiForwardedPrefix>() is null ? "absent" : "present"));
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Path = "/x";
				request.Request.Headers["X-Forwarded-Prefix"] = "/app001";
				request.Connection.RemoteIpAddress = IPAddress.Loopback;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using StreamReader reader = new(context.Response.Body);

		Assert.Equal("absent", await reader.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}
}
