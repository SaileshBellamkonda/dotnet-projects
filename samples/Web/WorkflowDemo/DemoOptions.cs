// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The demo's own settings, the configuration section <c>Demo</c>.</summary>
internal sealed record DemoOptions
{
	/// <summary>The key of the database to use instead of a container.</summary>
	public const string CONNECTION_STRING_KEY = "Demo:PostgreSql:ConnectionString";

	/// <summary>The key of the address of the web app that serves the REST API.</summary>
	public const string API_URL_KEY = "Demo:Api:Url";

	/// <summary>The key of the address of the web app that serves the screens.</summary>
	public const string UI_URL_KEY = "Demo:Ui:Url";

	private const string KESTREL_ENDPOINTS_KEY = "Kestrel:Endpoints";

	private const string HTTP_PREFIX = "http://";

	private const string DEFAULT_API_URL = "http://localhost:5280";

	private const string DEFAULT_UI_URL = "http://localhost:5281";

	/// <summary>Gets the connection string of the database to use, or <see langword="null"/> to start a container.</summary>
	/// <value>Never blank.</value>
	public string? ConnectionString { get; private init; }

	/// <summary>Gets whether a few instances are started when the demo starts.</summary>
	/// <value><see langword="true"/> unless <c>Demo:Seed</c> says otherwise.</value>
	public bool Seed { get; private init; }

	/// <summary>Gets the address the API app listens on.</summary>
	/// <value>A plain loopback authority such as <c>http://localhost:5280</c>, with no user name, path, query or fragment.</value>
	public required string ApiUrl { get; init; }

	/// <summary>Gets the address the UI app listens on.</summary>
	/// <value>A plain loopback authority such as <c>http://localhost:5280</c>, with no user name, path, query or fragment.</value>
	public required string UiUrl { get; init; }

	/// <summary>Reads the settings, and refuses what would make the demo unsafe to run.</summary>
	/// <param name="configuration">The configuration to read.</param>
	/// <param name="environment">The environment the demo runs in.</param>
	/// <returns>The settings.</returns>
	/// <exception cref="DemoStartupException">The environment is not Development, an address is not a plain loopback address, or a Kestrel endpoint is configured.</exception>
	public static DemoOptions Read(IConfiguration configuration, IHostEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentNullException.ThrowIfNull(environment);

		if (!environment.IsDevelopment())
		{
			throw new DemoStartupException(
				$"The workflow demo runs in the Development environment only, because it turns authorization off; this is '{environment.EnvironmentName}'. "
				+ "Set ASPNETCORE_ENVIRONMENT to Development, or start it with its launch profile.");
		}

		RefuseKestrelEndpoints(configuration);

		string? connectionString = configuration[CONNECTION_STRING_KEY];

		return new DemoOptions
		{
			ConnectionString = string.IsNullOrWhiteSpace(connectionString) ? null : connectionString,
			Seed = configuration.GetValue("Demo:Seed", defaultValue: true),
			ApiUrl = ReadLoopbackUrl(configuration, API_URL_KEY, DEFAULT_API_URL),
			UiUrl = ReadLoopbackUrl(configuration, UI_URL_KEY, DEFAULT_UI_URL),
		};
	}

	// Nobody has to sign in, so nothing outside this machine may reach either app. The value goes to Kestrel through UseUrls, which
	// splits it at ';' and reads host and path its own way, so only a plain address is accepted, and Kestrel gets it rebuilt.
	private static string ReadLoopbackUrl(IConfiguration configuration, string key, string fallback)
	{
		string value = configuration[key] is { Length: > 0 } configured ? configured : fallback;

		return TryGetLoopbackAuthority(value, out string? authority)
			? authority
			: throw new DemoStartupException(
				$"{key} must be a plain http address of this machine only: localhost or a loopback IP address with an optional port, "
				+ $"and no user name, path, query, fragment or second address, such as {fallback}; it is '{value}'.");
	}

	// A Kestrel:Endpoints setting overrides the address the demo gives Kestrel, and is not checked by anything else.
	private static void RefuseKestrelEndpoints(IConfiguration configuration)
	{
		if (configuration.GetSection(KESTREL_ENDPOINTS_KEY).GetChildren().Any())
		{
			throw new DemoStartupException(
				$"{KESTREL_ENDPOINTS_KEY} must not be set: it overrides {API_URL_KEY} and {UI_URL_KEY}, which are the only addresses the demo checks. "
				+ "Remove the endpoints, and use those two settings.");
		}
	}

	private static bool TryGetLoopbackAuthority(string value, [NotNullWhen(true)] out string? authority)
	{
		authority = null;

		// Uri reads some names as another host (it turns "loopback" into "localhost"), and Kestrel does not: the host must be written as parsed.
		string written = value.Trim();

		if (value.Contains(';', StringComparison.Ordinal)
			|| !written.StartsWith(HTTP_PREFIX, StringComparison.OrdinalIgnoreCase)
			|| !Uri.TryCreate(value, UriKind.Absolute, out Uri? url)
			|| url.Scheme != Uri.UriSchemeHttp
			|| url.UserInfo.Length > 0
			|| url.AbsolutePath != "/"
			|| url.Query.Length > 0
			|| url.Fragment.Length > 0
			|| !written.AsSpan(HTTP_PREFIX.Length).StartsWith(url.Host, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		string host;
		if (string.Equals(url.Host, "localhost", StringComparison.OrdinalIgnoreCase))
		{
			host = "localhost";
		}
		else if (IPAddress.TryParse(url.Host, out IPAddress? address) && IPAddress.IsLoopback(address))
		{
			host = address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
		}
		else
		{
			return false;
		}

		authority = new Uri($"{Uri.UriSchemeHttp}://{host}:{url.Port}").GetLeftPart(UriPartial.Authority);
		return true;
	}
}
