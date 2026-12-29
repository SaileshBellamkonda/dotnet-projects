// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>Where the demo keeps its workflows.</summary>
internal enum DemoStore
{
	/// <summary>A PostgreSQL database: the one of the connection string, or a container the demo starts.</summary>
	PostgreSql,

	/// <summary>The memory of the demo's own process, which needs no database and keeps nothing.</summary>
	InMemory,
}

/// <summary>The demo's own settings, the configuration section <c>Demo</c>.</summary>
internal sealed record DemoOptions
{
	/// <summary>The key of where the demo keeps its workflows.</summary>
	public const string STORE_KEY = "Demo:Store";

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

	/// <summary>Gets where the demo keeps its workflows.</summary>
	/// <value><see cref="DemoStore.PostgreSql"/> unless <c>Demo:Store</c> says otherwise.</value>
	public DemoStore Store { get; private init; }

	/// <summary>Gets the connection string of the database to use, or <see langword="null"/> to start a container.</summary>
	/// <value>Never blank, and always <see langword="null"/> with <see cref="DemoStore.InMemory"/>.</value>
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

	/// <summary>Gets the chat approval settings, or <see langword="null"/> without chat.</summary>
	/// <value><see langword="null"/> unless a chat service is set under <c>Demo:Chat</c>.</value>
	public DemoChatOptions? Chat { get; private init; }

	/// <summary>Reads the settings, and refuses what would make the demo unsafe to run.</summary>
	/// <param name="configuration">The configuration to read.</param>
	/// <param name="environment">The environment the demo runs in.</param>
	/// <returns>The settings.</returns>
	/// <exception cref="DemoStartupException">
	/// The environment is not Development, an address is not a plain loopback address, a Kestrel endpoint is configured, the
	/// store is unknown, a connection string is set together with the in-memory store, or the chat settings are not complete
	/// or put the chat address on the port of another one.
	/// </exception>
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

		DemoStore store = ReadStore(configuration);
		string? connectionString = configuration[CONNECTION_STRING_KEY];
		if (string.IsNullOrWhiteSpace(connectionString))
		{
			connectionString = null;
		}
		else if (store == DemoStore.InMemory)
		{
			// The message must not repeat the connection string, which may hold a password.
			throw new DemoStartupException(
				$"{STORE_KEY} is {DemoStore.InMemory}, which uses no database, and {CONNECTION_STRING_KEY} is set. "
				+ "Remove one of the two settings.");
		}

		string apiUrl = ReadLoopbackUrl(configuration, API_URL_KEY, DEFAULT_API_URL);
		string uiUrl = ReadLoopbackUrl(configuration, UI_URL_KEY, DEFAULT_UI_URL);
		DemoChatOptions? chat = DemoChatOptions.Read(configuration);

		// The chat address is the one a tunnel reaches, so nothing else may answer there. Port 0 is a free port of its own.
		if (chat is not null && new Uri(chat.Url).Port is > 0 and int port && (port == new Uri(apiUrl).Port || port == new Uri(uiUrl).Port))
		{
			throw new DemoStartupException($"{DemoChatOptions.URL_KEY} must have a port of its own, other than those of {API_URL_KEY} and {UI_URL_KEY}.");
		}

		return new DemoOptions
		{
			Store = store,
			ConnectionString = connectionString,
			Seed = configuration.GetValue("Demo:Seed", defaultValue: true),
			ApiUrl = apiUrl,
			UiUrl = uiUrl,
			Chat = chat,
		};
	}

	// Only the two names: Enum.TryParse would also take a number.
	private static DemoStore ReadStore(IConfiguration configuration)
	{
		string? value = configuration[STORE_KEY];
		if (string.IsNullOrWhiteSpace(value) || string.Equals(value, nameof(DemoStore.PostgreSql), StringComparison.OrdinalIgnoreCase))
		{
			return DemoStore.PostgreSql;
		}

		return string.Equals(value, nameof(DemoStore.InMemory), StringComparison.OrdinalIgnoreCase)
			? DemoStore.InMemory
			: throw new DemoStartupException($"{STORE_KEY} must be {DemoStore.PostgreSql} or {DemoStore.InMemory}; it is '{value}'.");
	}

	// Nobody has to sign in, so nothing outside this machine may reach either app. The value goes to Kestrel through UseUrls, which
	// splits it at ';' and reads host and path its own way, so only a plain address is accepted, and Kestrel gets it rebuilt.
	internal static string ReadLoopbackUrl(IConfiguration configuration, string key, string fallback)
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
