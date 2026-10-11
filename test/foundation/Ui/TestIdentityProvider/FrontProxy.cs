// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace GoldBull.Ui.TestIdentityProvider;

/// <summary>
/// Whether a <see cref="FrontProxy"/> leaves the path prefix in the request it passes on.
/// </summary>
public enum FrontProxyMode
{
	/// <summary>The upstream gets the path as it came, prefix included.</summary>
	KeepPrefix,

	/// <summary>The upstream gets the path without the prefix, and the prefix in <c>X-Forwarded-Prefix</c>.</summary>
	StripPrefix,
}

/// <summary>
/// A reverse proxy on a real, dynamically assigned Kestrel port, in front of any upstream, that serves it under a path
/// prefix the way a deployment behind a proxy does.
/// </summary>
/// <remarks>
/// <para>
/// It forwards <c>/&lt;prefix&gt;/{**rest}</c> (and the prefix alone) and nothing else; any other request is answered 404
/// by the proxy itself. TLS is imitated: the proxy itself speaks plain HTTP, and tells the upstream the request came in
/// over HTTPS to a public host name, as a TLS-terminating proxy does.
/// </para>
/// <para>
/// What the upstream is told is the proxy's own and replaces what a client sends: <c>X-Forwarded-For</c> is the client's
/// address as the proxy sees it, <c>X-Forwarded-Proto</c> is <c>https</c>, <c>X-Forwarded-Host</c> is the public host name,
/// and <c>X-Forwarded-Prefix</c> is the prefix when it is stripped (or when asked for) and absent otherwise (a chained proxy
/// passes these on instead, see <c>chained</c>). A client that
/// sends any of these headers, or the standard <c>Forwarded</c> header, does not get it through. YARP's
/// <c>PathRemovePrefix</c> sends no prefix header by itself, so this proxy writes it.
/// </para>
/// <para>
/// A path reaches the upstream as the client wrote it, except that YARP escapes the <c>%</c> of an encoded slash again:
/// <c>a%2Fb</c> arrives as <c>a%252Fb</c>, while <c>a%252Fb</c> arrives as written.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Shared test support: used by other test assemblies, which an internal type does not reach.")]
public sealed class FrontProxy : IAsyncDisposable
{
	private const string ROUTE_ID = "front";
	private const string CLUSTER_ID = "upstream";

	private readonly WebApplication _app;

	private FrontProxy(WebApplication app, Uri baseAddress, string prefix)
	{
		_app = app;
		BaseAddress = baseAddress;
		Prefix = prefix;
	}

	/// <summary>Gets the address the proxy answers on.</summary>
	/// <value>An <c>http</c> address on <c>127.0.0.1</c>, ending with a slash.</value>
	public Uri BaseAddress { get; }

	/// <summary>Gets the path prefix the proxy serves the upstream under.</summary>
	/// <value>The prefix, starting with a slash.</value>
	public string Prefix { get; }

	/// <summary>
	/// Starts a proxy.
	/// </summary>
	/// <param name="upstream">The address of the upstream: its base, to which the path is added.</param>
	/// <param name="prefix">The path prefix, starting with a slash and not ending with one, such as <c>/app001</c>.</param>
	/// <param name="mode">Whether the prefix is kept or stripped.</param>
	/// <param name="publicHost">The host name the proxy says the client asked for, in <c>X-Forwarded-Host</c>.</param>
	/// <param name="sendPrefixHeader">Whether a proxy that keeps the prefix also sends <c>X-Forwarded-Prefix</c>; a stripping proxy always does.</param>
	/// <param name="chained">
	/// Whether the proxy is a hop behind another one: it then keeps what the proxy before it said (<c>X-Forwarded-Proto</c>,
	/// <c>-Host</c> and <c>-Prefix</c> pass unchanged, its own prefix is added as another value of <c>X-Forwarded-Prefix</c> and
	/// its client address to <c>X-Forwarded-For</c>) instead of replacing it. Use it for the second proxy of two in a row.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the started proxy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="upstream"/>, <paramref name="prefix"/> or <paramref name="publicHost"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="prefix"/> does not start with a slash or ends with one.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public static async Task<FrontProxy> StartAsync(
		Uri upstream,
		string prefix,
		FrontProxyMode mode,
		string publicHost = "apps.example.com",
		bool sendPrefixHeader = false,
		bool chained = false,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(publicHost);

		if (prefix.Length < 2 || prefix[0] != '/' || prefix[^1] == '/')
		{
			throw new ArgumentException("The prefix starts with a slash and does not end with one.", nameof(prefix));
		}

		bool stripped = mode == FrontProxyMode.StripPrefix;
		bool sendsHeader = stripped || sendPrefixHeader;

		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		builder.Services.AddReverseProxy()
			.LoadFromMemory(
				[new RouteConfig { RouteId = ROUTE_ID, ClusterId = CLUSTER_ID, Match = new RouteMatch { Path = prefix + "/{**rest}" } }],
				[new ClusterConfig { ClusterId = CLUSTER_ID, Destinations = new Dictionary<string, DestinationConfig> { ["upstream"] = new() { Address = upstream.AbsoluteUri } } }])
			.AddTransforms(context =>
			{
				context.AddXForwardedFor(action: chained ? ForwardedTransformActions.Append : ForwardedTransformActions.Set);
				context.AddXForwardedProto(action: ForwardedTransformActions.Off);
				context.AddXForwardedHost(action: ForwardedTransformActions.Off);
				context.AddXForwardedPrefix(action: ForwardedTransformActions.Off);

				if (chained)
				{
					// A hop behind another proxy passes on what that one said and adds its own prefix to it.
					if (sendsHeader)
					{
						context.AddRequestHeader("X-Forwarded-Prefix", prefix, append: true);
					}
				}
				else
				{
					// Every forwarded header is the proxy's own: set where the proxy says something, removed where it says nothing.
					context.AddRequestHeader("X-Forwarded-Proto", "https", append: false);
					context.AddRequestHeader("X-Forwarded-Host", publicHost, append: false);
					context.AddRequestHeaderRemove("Forwarded");

					if (sendsHeader)
					{
						context.AddRequestHeader("X-Forwarded-Prefix", prefix, append: false);
					}
					else
					{
						context.AddRequestHeaderRemove("X-Forwarded-Prefix");
					}
				}

				if (stripped)
				{
					context.AddPathRemovePrefix(prefix);
				}
			});

		WebApplication app = builder.Build();
		app.MapReverseProxy();
		await app.StartAsync(cancellationToken).ConfigureAwait(false);

		return new FrontProxy(app, new Uri(new Uri(app.Urls.First()), "/"), prefix);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _app.DisposeAsync();
}
