// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using GoldBull.Ui.Shell.Server.Proxy;
using GoldBull.Ui.TestIdentityProvider;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>What the host saw of a request.</summary>
internal sealed record ProxySeen(string PathBase, string Path, string Scheme, string Host, string RecordedPrefix);

/// <summary>A cookie a response sets.</summary>
internal sealed record ProxyCookie(string Name, string Value, string? Path, bool Secure, bool HttpOnly, string? SameSite, bool Expired);

/// <summary>What a client got back.</summary>
internal sealed record ProxyReply(int Status, string? Location, string Body, IReadOnlyList<(string Name, string Value)> Headers)
{
	private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

	/// <summary>Gets the cookies the response sets, as the response says them.</summary>
	/// <value>One entry for each <c>Set-Cookie</c> header.</value>
	public IReadOnlyList<ProxyCookie> Cookies => [.. Headers.Where(static header => header.Name.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)).Select(static header => ParseCookie(header.Value))];

	/// <summary>Reads the body as JSON.</summary>
	/// <typeparam name="T">The type of the body.</typeparam>
	/// <returns>The body.</returns>
	public T Json<T>() => JsonSerializer.Deserialize<T>(Body, _json) ?? throw new InvalidOperationException("No JSON: " + Body);

	private static ProxyCookie ParseCookie(string line)
	{
		string[] parts = line.Split(';', StringSplitOptions.TrimEntries);
		string[] pair = parts[0].Split('=', 2);
		string? Attribute(string name) => parts.Skip(1).Select(static part => part.Split('=', 2)).FirstOrDefault(part => part[0].Equals(name, StringComparison.OrdinalIgnoreCase)) is { Length: 2 } found ? found[1] : null;
		bool Flag(string name) => parts.Skip(1).Any(part => part.Equals(name, StringComparison.OrdinalIgnoreCase));
		string? expires = Attribute("expires");
		bool expired = (expires is not null && DateTimeOffset.TryParse(expires, CultureInfo.InvariantCulture, out DateTimeOffset when) && when < DateTimeOffset.UtcNow) || pair.ElementAtOrDefault(1) is null or "";

		return new ProxyCookie(pair[0], pair.ElementAtOrDefault(1) ?? string.Empty, Attribute("path"), Flag("secure"), Flag("httponly"), Attribute("samesite"), expired);
	}
}

/// <summary>The upstream API, the shell host and the proxy in front of it, each on a port of its own.</summary>
/// <remarks>
/// The host runs on Kestrel in Development mode with the probe document and page below, the not-found page, a <c>/seen</c>
/// endpoint that reports what the host believes about the request, and an asset listed in the manifest of the project. The
/// proxy is a <see cref="FrontProxy"/> at <c>/app001</c>. Requests are written on a socket, so that the target is not rewritten.
/// </remarks>
internal sealed class PrefixProxyRig : IAsyncDisposable
{
	/// <summary>The prefix the proxy serves the host under.</summary>
	public const string PREFIX = "/app001";

	/// <summary>The host name the proxy says the client asked for.</summary>
	public const string PUBLIC_HOST = "apps.example.com";

	/// <summary>The prefix of the outer proxy, when there are two in a row.</summary>
	public const string OUTER_PREFIX = "/outer";

	/// <summary>The text of the static asset, as long as the manifest of the project says.</summary>
	public const string ASSET_TEXT = "// prefix probe asset";

	private readonly WebApplication _host;
	private readonly FrontProxy _proxy;
	private readonly FrontProxy? _outer;
	private readonly string _webRoot;
	private readonly LocalTestIdentityProvider? _identityProvider;
	private readonly RSA? _rsa;

	private PrefixProxyRig(UpstreamApi upstream, WebApplication host, FrontProxy proxy, FrontProxy? outer, ConcurrentQueue<string> hostRequests, string webRoot, LocalTestIdentityProvider? identityProvider, RSA? rsa)
	{
		_webRoot = webRoot;
		_outer = outer;
		_identityProvider = identityProvider;
		_rsa = rsa;
		Upstream = upstream;
		_host = host;
		_proxy = proxy;
		HostRequests = hostRequests;
	}

	/// <summary>Gets the API the host forwards to.</summary>
	public UpstreamApi Upstream { get; }

	/// <summary>Gets the raw targets that reached the host.</summary>
	public ConcurrentQueue<string> HostRequests { get; }

	/// <summary>Gets the address a client uses: the proxy, or the outer one of two.</summary>
	public Uri ClientAddress => (_outer ?? _proxy).BaseAddress;

	/// <summary>Gets the address of the identity provider, in <c>Oidc</c> mode.</summary>
	public Uri? IdentityProviderAddress { get; private set; }

	/// <summary>Gets the address of the host itself, past the proxy.</summary>
	public Uri HostAddress => new(_host.Urls.First());

	/// <summary>Starts the three servers.</summary>
	/// <param name="mode">Whether the proxy keeps or strips the prefix.</param>
	/// <param name="sendsPrefixHeader">Whether a proxy that keeps the prefix also sends <c>X-Forwarded-Prefix</c>.</param>
	/// <param name="trustLoopback">The value of <c>Ui:Proxy:TrustLoopback</c>.</param>
	/// <param name="configuredPathBase">The value of <c>Ui:Proxy:PathBase</c>, or <see langword="null"/> to set none.</param>
	/// <param name="oidc">Whether the host signs in with OpenID Connect, against a test identity provider on a port of its own, instead of the fixed development user.</param>
	/// <param name="forwardLimit">The value of <c>Ui:Proxy:ForwardLimit</c>, or <see langword="null"/> for the default.</param>
	/// <param name="outerMode">
	/// When it has a value, a second proxy at <c>/outer</c> in that mode stands in front of the first one, which is then a hop
	/// behind it (chained), and a client uses the outer one: two proxies in a row.
	/// </param>
	/// <param name="knownProxies">The values of <c>Ui:Proxy:KnownProxies</c>, or <see langword="null"/> for none.</param>
	/// <param name="allowedHosts">The values of <c>Ui:Proxy:AllowedHosts</c>, or <see langword="null"/> for none.</param>
	/// <returns>The rig.</returns>
	public static async Task<PrefixProxyRig> StartAsync(
		FrontProxyMode mode,
		bool sendsPrefixHeader = false,
		bool trustLoopback = true,
		string? configuredPathBase = PREFIX,
		bool oidc = false,
		int? forwardLimit = null,
		FrontProxyMode? outerMode = null,
		string[]? knownProxies = null,
		string[]? allowedHosts = null)
	{
		UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		ConcurrentQueue<string> hostRequests = new();
		string webRoot = Directory.CreateTempSubdirectory("prefix-rig-").FullName;
		await File.WriteAllTextAsync(Path.Combine(webRoot, "prefix-probe.js"), ASSET_TEXT, TestContext.Current.CancellationToken).ConfigureAwait(true);

		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			WebRootPath = webRoot,
			EnvironmentName = "Development",
			ApplicationName = typeof(SignInTestHost).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
		});
		builder.Logging.ClearProviders();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["Authentication:Mode"] = "Development",
			["Ui:Proxy:TrustLoopback"] = trustLoopback ? "true" : "false",
		};

		if (configuredPathBase is not null)
		{
			settings["Ui:Proxy:PathBase"] = configuredPathBase;
		}

		LocalTestIdentityProvider? identityProvider = null;
		RSA? rsa = null;

		if (oidc)
		{
			rsa = RSA.Create(2048);
			identityProvider = new LocalTestIdentityProvider { RequireProofKey = true };
			Uri authority = identityProvider.StartOnRealKestrelServer(new RsaSecurityKey(rsa) { KeyId = "test-key" }, "https://local-test-idp", "default-api");
			settings["Authentication:Mode"] = "Oidc";
			settings["Authentication:Oidc:Authority"] = authority.AbsoluteUri;
			settings["Authentication:Oidc:ClientId"] = "ui-test";
			settings["Authentication:Oidc:ClientSecret"] = "test-secret";
			settings["Authentication:Oidc:Scope"] = "openid profile";
			builder.Services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, static options => options.RequireHttpsMetadata = false);
		}

		if (forwardLimit is { } limit)
		{
			settings["Ui:Proxy:ForwardLimit"] = limit.ToString(CultureInfo.InvariantCulture);
		}

		for (int index = 0; index < (knownProxies?.Length ?? 0); index++)
		{
			settings[$"Ui:Proxy:KnownProxies:{index}"] = knownProxies![index];
		}

		for (int index = 0; index < (allowedHosts?.Length ?? 0); index++)
		{
			settings[$"Ui:Proxy:AllowedHosts:{index}"] = allowedHosts![index];
		}

		builder.Configuration.AddInMemoryCollection(settings);
		builder.AddUiShellServer();
		builder.Services.AddSingleton(new UiDownstreamApi("orders") { ServerBaseAddress = upstream.Address });

		WebApplication host = builder.Build();
		host.Use((context, next) =>
		{
			hostRequests.Enqueue(context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()?.RawTarget ?? string.Empty);

			return next(context);
		});
		// What the host believes of a request, at the address it has and at the one a proxy that keeps the prefix leaves in it.
		Func<HttpContext, IResult> seen = static context => Results.Json(new ProxySeen(
			context.Request.PathBase.Value ?? string.Empty,
			context.Request.Path.Value ?? string.Empty,
			context.Request.Scheme,
			context.Request.Host.Value ?? string.Empty,
			context.Features.Get<UiForwardedPrefix>()?.Prefix.Value ?? string.Empty));
		Func<HttpContext, IResult> remote = static context => Results.Text(context.Connection.RemoteIpAddress?.ToString() ?? string.Empty);
		host.MapGet("/seen/{**rest}", seen);
		host.MapGet("/app001/seen/{**rest}", seen);
		host.MapGet("/remote", remote);
		host.MapGet("/app001/remote", remote);
		// The page a shell has at this address; the status the request had is kept when it is executed again.
		host.MapGet("/not-found", static (HttpContext context) => Results.Text($"not-found page at {context.Request.PathBase}"));
		host.MapUiShellServer<PrefixProbeDocument>();
		await host.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		FrontProxy proxy = await FrontProxy.StartAsync(
			new Uri(host.Urls.First()),
			PREFIX,
			mode,
			PUBLIC_HOST,
			sendsPrefixHeader,
			chained: outerMode is not null,
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		FrontProxy? outer = outerMode is { } outerKind
			? await FrontProxy.StartAsync(proxy.BaseAddress, OUTER_PREFIX, outerKind, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true)
			: null;

		return new PrefixProxyRig(upstream, host, proxy, outer, hostRequests, webRoot, identityProvider, rsa)
		{
			IdentityProviderAddress = identityProvider is null ? null : new Uri(settings["Authentication:Oidc:Authority"]!),
		};
	}

	/// <summary>Sends a request to the proxy as a client writes it, on a socket, so that the target is not rewritten.</summary>
	/// <param name="method">The method.</param>
	/// <param name="target">The raw request target.</param>
	/// <param name="forwarderHeader">Whether to send the header that marks a call of the forwarder.</param>
	/// <param name="extraHeaders">Headers a client adds, such as forged forwarded ones; none by default.</param>
	/// <returns>The reply.</returns>
	public Task<ProxyReply> SendAsync(string method, string target, bool? forwarderHeader = null, (string Name, string Value)[]? extraHeaders = null)
		=> SendRawAsync(
			ClientAddress,
			method,
			target,
			[.. forwarderHeader == true ? [(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE)] : Array.Empty<(string, string)>(), .. extraHeaders ?? []]);

	/// <summary>Sends a request to the host itself, past the proxy, as a client on the same machine would.</summary>
	/// <param name="target">The raw request target.</param>
	/// <param name="headers">The headers to send besides <c>Host</c>.</param>
	/// <returns>The reply.</returns>
	public Task<ProxyReply> SendToHostAsync(string target, params (string Name, string Value)[] headers)
		=> SendRawAsync(HostAddress, "GET", target, headers);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_outer is not null)
		{
			await _outer.DisposeAsync().ConfigureAwait(true);
		}

		await _proxy.DisposeAsync().ConfigureAwait(true);
		await _host.DisposeAsync().ConfigureAwait(true);
		await Upstream.DisposeAsync().ConfigureAwait(true);

		if (_identityProvider is not null)
		{
			await _identityProvider.DisposeAsync().ConfigureAwait(true);
		}

		_rsa?.Dispose();
		Directory.Delete(_webRoot, recursive: true);
	}

	/// <summary>Sends a request to any address of the rig, as a client writes it.</summary>
	/// <param name="address">The server to connect to.</param>
	/// <param name="method">The method.</param>
	/// <param name="target">The raw request target.</param>
	/// <param name="headers">The headers to send besides <c>Host</c>.</param>
	/// <returns>The reply.</returns>
	public static Task<ProxyReply> SendToAsync(Uri address, string method, string target, params (string Name, string Value)[] headers)
		=> SendRawAsync(address, method, target, headers);

	private static async Task<ProxyReply> SendRawAsync(Uri address, string method, string target, (string Name, string Value)[] headers)
	{
		using TcpClient tcp = new();
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));

		await tcp.ConnectAsync(address.Host, address.Port, timeout.Token).ConfigureAwait(false);
		NetworkStream stream = tcp.GetStream();
		StringBuilder request = new();
		request.Append(CultureInfo.InvariantCulture, $"{method} {target} HTTP/1.1\r\nHost: {address.Authority}\r\nConnection: close\r\n");

		foreach ((string name, string value) in headers)
		{
			request.Append(CultureInfo.InvariantCulture, $"{name}: {value}\r\n");
		}

		if (method == "POST")
		{
			request.Append("Content-Length: 0\r\n");
		}

		request.Append("\r\n");
		await stream.WriteAsync(Encoding.Latin1.GetBytes(request.ToString()), timeout.Token).ConfigureAwait(false);
		await stream.FlushAsync(timeout.Token).ConfigureAwait(false);

		using MemoryStream received = new();
		await stream.CopyToAsync(received, timeout.Token).ConfigureAwait(false);

		return Parse(Encoding.UTF8.GetString(received.ToArray()));
	}

	private static ProxyReply Parse(string text)
	{
		int headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
		string head = headerEnd < 0 ? text : text[..headerEnd];
		string body = headerEnd < 0 ? string.Empty : text[(headerEnd + 4)..];
		string[] lines = head.Split("\r\n");
		int status = int.Parse(lines[0].AsSpan(9, 3), CultureInfo.InvariantCulture);
		string? location = lines.Skip(1).Select(static line => line.Split(':', 2)).FirstOrDefault(static pair => pair.Length == 2 && pair[0].Equals("Location", StringComparison.OrdinalIgnoreCase))?[1].Trim();
		bool chunked = lines.Skip(1).Any(static line => line.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) && line.Contains("chunked", StringComparison.OrdinalIgnoreCase));

		(string, string)[] headers = [.. lines.Skip(1).Select(static line => line.Split(':', 2)).Where(static pair => pair.Length == 2).Select(static pair => (pair[0].Trim(), pair[1].Trim()))];

		return new ProxyReply(status, location, chunked ? Dechunk(body) : body, headers);
	}

	// The text of a chunked body, read by the sizes that precede each chunk (counted in bytes, so the text is measured as such).
	private static string Dechunk(string body)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(body);
		using MemoryStream result = new();
		int position = 0;

		while (position < bytes.Length)
		{
			int lineEnd = Array.IndexOf(bytes, (byte)'\r', position);

			if (lineEnd < 0 || !int.TryParse(Encoding.ASCII.GetString(bytes, position, lineEnd - position).Split(';')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int size) || size == 0)
			{
				break;
			}

			result.Write(bytes, lineEnd + 2, size);
			position = lineEnd + 2 + size + 2;
		}

		return Encoding.UTF8.GetString(result.ToArray());
	}
}

/// <summary>A root component that renders the base address and the address the host believes it has, for the tests that read them.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "A root component of the mapped test host, which the endpoint builder finds by reflection.")]
public sealed class PrefixProbeDocument : ComponentBase
{
	[Inject]
	private NavigationManager Navigation { get; set; } = default!;

	/// <inheritdoc/>
	protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string baseHref = WebUtility.HtmlEncode(new Uri(Navigation.BaseUri).AbsolutePath);
		string baseUri = WebUtility.HtmlEncode(Navigation.BaseUri);
		builder.AddMarkupContent(0, $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" /><base href=\"{baseHref}\" /><meta name=\"seen-base-uri\" content=\"{baseUri}\" /></head><body></body></html>");
	}
}

/// <summary>A page at a fixed address, so that the endpoint that renders the document exists.</summary>
[Route("/prefix-probe")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "A routable component of the mapped test host, which the endpoint builder finds by reflection.")]
public sealed class PrefixProbePage : ComponentBase
{
}
