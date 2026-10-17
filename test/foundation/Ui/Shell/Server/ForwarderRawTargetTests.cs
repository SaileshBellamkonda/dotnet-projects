// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// What a real Kestrel host forwards for a request target written by hand, in the origin form, in the absolute form and
/// with a <c>#</c> in its path.
/// </summary>
/// <remarks>
/// A browser sends none of the unusual forms, so the requests are written to a socket. Every request that is served is
/// asserted to have reached the host with the target as written, so a result cannot come from a host that was never given
/// one. Kestrel refuses a raw <c>#</c> in the request target with 400 (RFC 9112 section 3.2.1: the origin form is a path and
/// a query), before any middleware runs, so a <c>#</c> reaches the forwarder only as <c>%23</c>; what the forwarder does
/// with a <c>#</c> in a raw target it is handed is covered without a server by <c>UiForwarderTargetTests</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ForwarderRawTargetTests
{
	[Theory]
	[InlineData("/_api/orders/items/a%2Fb", "/api/items/a%2Fb")]
	[InlineData("/_api/orders/items/a%252Fb", "/api/items/a%252Fb")]
	[InlineData("/_api/orders/items/a%2541b", "/api/items/a%2541b")]
	[InlineData("http://{HOST}/_api/orders/items/a%2Fb", "/api/items/a%2Fb")]
	[InlineData("http://{HOST}/_api/orders/items/a%252Fb?x=1", "/api/items/a%252Fb?x=1")]
	[InlineData("/_api/orders/items/a%23frag", "/api/items/a%23frag")]
	[InlineData("/_api/orders/items/a%252Fb%23frag", "/api/items/a%252Fb%23frag")]
	[InlineData("/_api/orders/items/a%23b%2Fc", "/api/items/a%23b%2Fc")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATarget_ReachesTheApiAsItWasWritten(string target, string expectedUpstream)
	{
		ArgumentNullException.ThrowIfNull(target);

		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		List<string> seen = [];
		await using WebApplication app = Build(upstream, seen);
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Uri address = new(app.Urls.First());

		int status = await SendAsync(address, target, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(200, status);
		(string forwarded, _) = Assert.Single(upstream.Requests);
		Assert.Equal(expectedUpstream, forwarded);
		AssertTargetSeen(seen, target.Replace("{HOST}", address.Authority, StringComparison.Ordinal));
	}

	[Theory]
	// The first target is normalized by the server to /_api/secret, an API the host does not have, before the forwarder reads it.
	[InlineData("http://{HOST}/_api/orders/../secret", 404)]
	[InlineData("http://{HOST}/_api/orders/items/..%2F..%2Fx", 400)]
	[InlineData("/_api/orders/items/a%23/../../x", 400)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATraversal_IsRefused_InEveryForm(string target, int expectedStatus)
	{
		ArgumentNullException.ThrowIfNull(target);

		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		List<string> seen = [];
		await using WebApplication app = Build(upstream, seen);
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Uri address = new(app.Urls.First());

		int status = await SendAsync(address, target, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expectedStatus, status);
		Assert.Empty(upstream.Requests);
		AssertTargetSeen(seen, target.Replace("{HOST}", address.Authority, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("/_api/orders/items/a#frag")]
	[InlineData("/_api/orders/items/a%252Fb#frag")]
	[InlineData("/_api/orders/items/a#b%2Fc")]
	[InlineData("/_api/orders/items/a#/../../x")]
	[InlineData("http://{HOST}/_api/orders/items/a#/../x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHashInTheTarget_IsRefusedByTheServer_AndNothingReachesTheApi(string target)
	{
		ArgumentNullException.ThrowIfNull(target);

		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		List<string> seen = [];
		await using WebApplication app = Build(upstream, seen);
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Uri address = new(app.Urls.First());

		int status = await SendAsync(address, target, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Kestrel answers 400 to a request target that holds a '#', before the host sees the request.
		Assert.Equal(400, status);
		Assert.Empty(upstream.Requests);
		lock (seen)
		{
			Assert.Empty(seen);
		}
	}

	private static void AssertTargetSeen(List<string> seen, string expectedTarget)
	{
		lock (seen)
		{
			Assert.Contains(expectedTarget, seen);
			Assert.All(seen, static target => Assert.False(string.IsNullOrEmpty(target), "A request reached the host with no raw target."));
		}
	}

	private static WebApplication Build(UpstreamApi upstream, List<string> seen)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			EnvironmentName = "Development",
			ApplicationName = typeof(SignInTestHost).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
		});
		builder.Logging.ClearProviders();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["Authentication:Mode"] = "Development" });
		builder.AddUiShellServer();
		builder.Services.AddSingleton(new UiDownstreamApi("orders") { ServerBaseAddress = upstream.Address });

		WebApplication app = builder.Build();
		app.Use((context, next) =>
		{
			lock (seen)
			{
				seen.Add(context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? string.Empty);
			}

			return next(context);
		});
		app.MapUiShellServer<TestDocument>();

		return app;
	}

	private static async Task<int> SendAsync(Uri address, string target, CancellationToken cancellationToken)
	{
		using TcpClient tcp = new();
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(15));

		await tcp.ConnectAsync(address.Host, address.Port, timeout.Token).ConfigureAwait(false);
		NetworkStream stream = tcp.GetStream();
		string request = $"GET {target.Replace("{HOST}", address.Authority, StringComparison.Ordinal)} HTTP/1.1\r\nHost: {address.Authority}\r\n{UiHostEndpoints.ANTI_FORGERY_HEADER_NAME}: {UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE}\r\nConnection: close\r\n\r\n";
		await stream.WriteAsync(Encoding.Latin1.GetBytes(request), timeout.Token).ConfigureAwait(false);
		await stream.FlushAsync(timeout.Token).ConfigureAwait(false);

		using MemoryStream received = new();
		try
		{
			await stream.CopyToAsync(received, timeout.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is OperationCanceledException or IOException)
		{
			// Whatever arrived before the connection ended is what is judged.
		}

		string text = Encoding.Latin1.GetString(received.ToArray());

		return text.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) && int.TryParse(text.AsSpan(9, 3), CultureInfo.InvariantCulture, out int status) ? status : 0;
	}
}
