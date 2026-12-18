// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Hosts the API in-process with a given configuration.
/// </summary>
/// <remarks>
/// <strong>Configuration arrives as environment variables, not as an in-memory source, and that is forced.</strong>
/// The API reads its options eagerly — it has to, because the task-hub list decides which stores get registered
/// and the auth settings decide which security services do, both of which happen before <c>Build()</c>. But
/// <c>WebApplicationFactory</c> hosts a top-level-statements app through <c>HostFactoryResolver</c>, which runs
/// <c>Main</c> and only intercepts at <c>Build()</c> — so anything added via <c>ConfigureAppConfiguration</c> or
/// <c>UseSetting</c> lands *after* the app has already read its configuration and is silently ignored.
/// <c>WebApplication.CreateBuilder</c> adds <c>AddEnvironmentVariables()</c> at construction, so this is the one
/// channel that is in place early enough.
/// <para>
/// Environment variables are process-global, so every test using this factory must run serially — see
/// <see cref="WorkflowApiCollection"/>. Disposal stops the host and then gives the variables the values they had before,
/// so one test's configuration cannot leak into the next.
/// </para>
/// <para>
/// <strong>No database is reachable, and none is needed.</strong> Everything asserted here — the OpenAPI document,
/// the authorization surface, task-hub routing — is decided before any store is touched.
/// </para>
/// <para>
/// Public because <c>Workflow.Store.Http.Tests</c> and the two workflow Selenium projects reuse this factory through a
/// <c>ProjectReference</c>. The browser tests host a real, fake-backed API with it, on a real (dynamically assigned)
/// Kestrel port via <see cref="WebApplicationFactory{TEntryPoint}.UseKestrel(int)"/>.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from Workflow.Store.Http.Tests and the workflow Selenium projects via ProjectReference.")]
public sealed class WorkflowApiFactory : WebApplicationFactory<Program>
{
	/// <summary>A connection string that parses and reaches nothing: the startup schema check fails on it at once, with no network wait.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	public const string UNUSED_CONNECTION_STRING = "Host=/nonexistent/unused;Database=unused;Username=unused;Password=unused";

	private const string ENVIRONMENT_VARIABLE = "ASPNETCORE_ENVIRONMENT";

	private readonly List<(string Name, string? Previous)> _appliedVariables = [];
	private readonly ConcurrentQueue<string> _requests = new();
	private FakeWorkflowStore? _kestrelStore;
	private FakeWorkflowClient? _kestrelClient;
	private string? _kestrelTaskHub;
	private IReadOnlyList<WorkflowApiExtraHub> _kestrelExtraHubs = [];
	private (SecurityKey SigningKey, string Issuer, string Audience)? _kestrelSigningKey;
	private NpgsqlDataSource? _kestrelRealStoreDataSource;
	private string? _kestrelRealStoreTaskHub;

	/// <summary>Initializes a factory that hosts the API with the given settings.</summary>
	/// <param name="settings">Configuration entries in <c>Section:Key</c> form.</param>
	/// <param name="environmentName">The host environment name. Several behaviours are confined to Development.</param>
	/// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
	public WorkflowApiFactory(IReadOnlyDictionary<string, string?> settings, string environmentName = "Development")
	{
		ArgumentNullException.ThrowIfNull(settings);

		Set(ENVIRONMENT_VARIABLE, environmentName);
		foreach ((string key, string? value) in settings)
		{
			Set(key.Replace(":", "__", StringComparison.Ordinal), value);
		}
	}

	/// <summary>Gets the requests the API received, as <c>METHOD /path</c> without the query, in order of arrival.</summary>
	/// <value>What this factory's own host saw since it started; a host made with a <c>With*</c> member keeps its own log out of reach.</value>
	/// <remarks>A test of a user interface uses it to prove what the interface did not ask for, which the fakes behind the API cannot tell from what the API refused.</remarks>
	public IReadOnlyList<string> RequestLog => [.. _requests];

	/// <summary>Builds the settings for a host with authorization switched off.</summary>
	/// <param name="taskHub">The single task hub to configure.</param>
	/// <returns>The configuration entries.</returns>
	public static Dictionary<string, string?> UnsecuredSettings(string taskHub = "default") => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = UNUSED_CONNECTION_STRING,
	};

	/// <summary>Adds task hubs to a set of settings.</summary>
	/// <param name="settings">The settings to add to, as <see cref="UnsecuredSettings"/> or <see cref="SecuredSettings"/> built them.</param>
	/// <param name="taskHubs">The names of the hubs to add; each gets a connection string that parses but is never opened.</param>
	/// <returns><paramref name="settings"/> itself, so that the call can be nested in the constructor's argument.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="taskHubs"/> is <see langword="null"/>.</exception>
	/// <remarks>A hub that is configured needs its fakes too, or the API dials the string: see <see cref="StartOnRealKestrelServer"/>.</remarks>
	public static Dictionary<string, string?> WithTaskHubs(Dictionary<string, string?> settings, params string[] taskHubs)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(taskHubs);

		foreach (string taskHub in taskHubs)
		{
			settings[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = UNUSED_CONNECTION_STRING;
		}

		return settings;
	}

	/// <summary>Builds the settings for a host requiring bearer tokens from a given authority.</summary>
	/// <param name="taskHub">The single task hub to configure.</param>
	/// <returns>The configuration entries.</returns>
	public static Dictionary<string, string?> SecuredSettings(string taskHub = "default") => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:Authority"] = "https://localhost/unreachable-issuer",
		["WorkflowApi:Authentication:Audience"] = "workflow-api-tests",
		["WorkflowApi:Authentication:RequireHttpsMetadata"] = "false",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = UNUSED_CONNECTION_STRING,
	};

	/// <summary>Hosts the API with a fake store standing in for the configured one.</summary>
	/// <param name="store">The fake to resolve for <paramref name="taskHub"/>.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <returns>A factory whose host resolves the fake. Dispose it, not this one.</returns>
	/// <remarks>
	/// <strong>Service overrides reach the host even though configuration overrides do not.</strong> The two go
	/// through different doors: the app reads configuration eagerly, before <c>Build()</c>, which is the point
	/// <c>HostFactoryResolver</c> intercepts — but services are still being registered at that moment, so
	/// <c>ConfigureTestServices</c> lands in time.
	/// </remarks>
	public WebApplicationFactory<Program> WithStore(FakeWorkflowStore store, string taskHub = "default")
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowStore>(taskHub, (_, _) => store)));

	/// <summary>Hosts the API with a fake client standing in for the real one.</summary>
	/// <param name="client">The fake to resolve for <paramref name="taskHub"/>.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <returns>A factory whose host resolves the fake. Dispose it, not this one.</returns>
	public WebApplicationFactory<Program> WithClient(FakeWorkflowClient client, string taskHub = "default")
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowClient>(taskHub, (_, _) => client)));

	/// <summary>Hosts the API with a fake dynamic API-key store standing in for one a real deployment would register via <c>AddPostgreSqlApiKeyStore</c>.</summary>
	/// <param name="apiKeyStore">The fake to resolve.</param>
	/// <param name="timeProvider">A clock to resolve for <see cref="TimeProvider"/>, or <see langword="null"/> to leave the host's own.</param>
	/// <returns>A factory whose host resolves the fake. Dispose it, not this one.</returns>
	/// <remarks>
	/// Registered non-keyed, matching <see cref="IWorkflowApiKeyStore"/>'s own shape — one store serves every hub
	/// via a call parameter, unlike the per-hub-keyed <see cref="IWorkflowStore"/> the other <c>With*</c> helpers
	/// register.
	/// </remarks>
	public WebApplicationFactory<Program> WithApiKeyStore(IWorkflowApiKeyStore apiKeyStore, TimeProvider? timeProvider = null)
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddSingleton(apiKeyStore);
			if (timeProvider is not null)
			{
				services.AddSingleton(timeProvider);
			}
		}));

	/// <summary>Hosts the API with a clock a test moves, which the API-key failure throttle reads.</summary>
	/// <param name="timeProvider">The clock to resolve for <see cref="TimeProvider"/>.</param>
	/// <returns>A factory whose host resolves the clock. Dispose it, not this one.</returns>
	/// <remarks>Does not compose with the other <c>With*</c> members; to combine it with a fake key store, pass the clock to <see cref="WithApiKeyStore"/>.</remarks>
	public WebApplicationFactory<Program> WithTimeProvider(TimeProvider timeProvider)
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(timeProvider)));

	/// <summary>Hosts the API with both a fake store and a fake dynamic API-key store, for callers that need both at once.</summary>
	/// <param name="store">The fake to resolve for <paramref name="taskHub"/>.</param>
	/// <param name="apiKeyStore">The fake to resolve for <see cref="IWorkflowApiKeyStore"/>.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <returns>A factory whose host resolves both fakes. Dispose it, not this one.</returns>
	/// <remarks>
	/// See <see cref="WithStoreAndClient"/>'s own remarks for why this exists as one call rather than two chained
	/// ones — the same non-composing pitfall applies here.
	/// </remarks>
	public WebApplicationFactory<Program> WithStoreAndApiKeyStore(FakeWorkflowStore store, IWorkflowApiKeyStore apiKeyStore, string taskHub = "default")
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>(taskHub, (_, _) => store);
			services.AddSingleton(apiKeyStore);
		}));

	/// <summary>Hosts the API with both a fake store and a fake client, for callers that need both at once.</summary>
	/// <param name="store">The fake to resolve for <paramref name="taskHub"/>'s reads.</param>
	/// <param name="client">The fake to resolve for <paramref name="taskHub"/>'s writes.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <returns>A factory whose host resolves both fakes. Dispose it, not this one.</returns>
	/// <remarks>
	/// <see cref="WithStore"/> and <see cref="WithClient"/> each return a fresh <c>WithWebHostBuilder</c>-derived
	/// factory, so calling one after the other does not compose — the second call's configuration would layer onto
	/// a different instance than the first. A caller needing both registers them together in one call instead.
	/// </remarks>
	public WebApplicationFactory<Program> WithStoreAndClient(FakeWorkflowStore store, FakeWorkflowClient client, string taskHub = "default")
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>(taskHub, (_, _) => store);
			services.AddKeyedSingleton<IWorkflowClient>(taskHub, (_, _) => client);
		}));

	/// <summary>Hosts the API with both a fake store and a locally controlled JWT signing key, for callers that need both at once.</summary>
	/// <param name="store">The fake to resolve for <paramref name="taskHub"/>.</param>
	/// <param name="signingKey">The key to validate incoming tokens against - the same key they were signed with.</param>
	/// <param name="issuer">The issuer every accepted token must carry.</param>
	/// <param name="audience">The audience every accepted token must carry.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <returns>A factory whose host resolves the fake and validates against the given key. Dispose it, not this one.</returns>
	/// <remarks>
	/// See <see cref="WithStoreAndClient"/>'s own remarks for why this exists as one call rather than two chained
	/// ones — the same non-composing pitfall applies here.
	/// </remarks>
	public WebApplicationFactory<Program> WithStoreAndLocalJwtSigningKey(FakeWorkflowStore store, SecurityKey signingKey, string issuer, string audience, string taskHub = "default")
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>(taskHub, (_, _) => store);
			ConfigureLocalSigningKey(services, signingKey, issuer, audience);
		}));

	/// <summary>
	/// Hosts the API with JWT validation pointed at a locally controlled signing key instead of a real OIDC
	/// authority, so a test can present a token <see cref="JwtTestTokenFactory"/> minted and receive a genuine
	/// <c>200 OK</c> rather than only ever proving the 401 path.
	/// </summary>
	/// <param name="signingKey">The key to validate incoming tokens against - the same key they were signed with.</param>
	/// <param name="issuer">The issuer every accepted token must carry.</param>
	/// <param name="audience">The audience every accepted token must carry.</param>
	/// <param name="configureServices">
	/// An optional extra service-configuration hook, run in the same <c>ConfigureTestServices</c> call as the
	/// signing-key setup — needed because a second, separately chained <c>With*</c>/<c>WithWebHostBuilder</c> call
	/// would land on a different <c>DelegatedWebApplicationFactory</c> instance and never take effect together with
	/// this one (see <see cref="WithStoreAndClient"/>'s remarks for the general pitfall).
	/// </param>
	/// <returns>A factory whose host validates against the given key. Dispose it, not this one.</returns>
	/// <remarks>
	/// Must be paired with <see cref="SecuredSettings"/> - authentication has to be enabled for there to be a JWT
	/// Bearer handler here to reconfigure at all. Discovery is bypassed entirely (<c>Authority</c> cleared, an
	/// empty <see cref="OpenIdConnectConfiguration"/> substituted) rather than pointed at a fake endpoint, since
	/// nothing in this repo's test environment can serve real OIDC discovery metadata.
	/// </remarks>
	public WebApplicationFactory<Program> WithLocalJwtSigningKey(SecurityKey signingKey, string issuer, string audience, Action<IServiceCollection>? configureServices = null)
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			ConfigureLocalSigningKey(services, signingKey, issuer, audience);
			configureServices?.Invoke(services);
		}));

	/// <summary>
	/// Hosts the API with both fakes, listening on a real, dynamically assigned Kestrel port a browser can
	/// navigate to.
	/// </summary>
	/// <param name="store">The fake to resolve for <paramref name="taskHub"/>'s reads.</param>
	/// <param name="client">The fake to resolve for <paramref name="taskHub"/>'s writes.</param>
	/// <param name="taskHub">The hub key to override.</param>
	/// <param name="localJwtSigningKey">
	/// When set (with <see cref="SecuredSettings"/>), validates incoming tokens against this key instead of a real
	/// OIDC authority - see <see cref="WithLocalJwtSigningKey"/>. <see langword="null"/> for an unsecured host.
	/// </param>
	/// <param name="extraHubs">
	/// Further hubs to give fakes, beside <paramref name="taskHub"/>; <see langword="null"/> (the default) for none. Each must also
	/// be configured, see <see cref="WithTaskHubs"/>.
	/// </param>
	/// <returns>The real base address the host is listening on.</returns>
	/// <remarks>
	/// <strong>Applies the fakes to <see langword="this"/> instance directly, unlike <see cref="WithStoreAndClient"/>.</strong>
	/// <c>UseKestrel</c> only takes effect on the exact instance whose <c>StartServer()</c>/<c>CreateClient()</c>
	/// runs: <c>WithWebHostBuilder</c>'s returned <c>DelegatedWebApplicationFactory</c> does not propagate it, and calling
	/// <c>UseKestrel</c> on that returned instance silently binds to Kestrel's own default (<c>http://localhost:5000</c>)
	/// instead of a dynamic port. The fakes are stashed in fields and
	/// applied from this factory's own <see cref="ConfigureWebHost"/> override instead, so
	/// <c>UseKestrel</c>/<c>StartServer</c> below run on the one instance that actually honors them.
	/// </remarks>
	public Uri StartOnRealKestrelServer(
		FakeWorkflowStore store,
		FakeWorkflowClient client,
		string taskHub = "default",
		(SecurityKey SigningKey, string Issuer, string Audience)? localJwtSigningKey = null,
		IReadOnlyList<WorkflowApiExtraHub>? extraHubs = null)
	{
		_kestrelExtraHubs = extraHubs ?? [];
		_kestrelStore = store;
		_kestrelClient = client;
		_kestrelTaskHub = taskHub;
		_kestrelSigningKey = localJwtSigningKey;
		UseKestrel(0);
		StartServer();
		return ClientOptions.BaseAddress;
	}

	/// <summary>
	/// Hosts the API with a real, PostgreSQL-backed store for one hub, listening on a real, dynamically assigned
	/// Kestrel port a separate worker process can reach over an actual socket — unlike every other <c>Start*</c>/
	/// <c>With*</c> member here, which either stays in-memory or hosts fakes.
	/// </summary>
	/// <param name="dataSource">
	/// The shared data source every store this factory creates reads from — e.g. <c>PostgreSqlContainerFixture.DataSource</c>.
	/// Registered as a keyed override for <paramref name="taskHub"/>, replacing the pool the settings passed to this
	/// factory's constructor would otherwise point <c>AddNpgsqlDataSource</c> at — the same override
	/// <c>HttpWorkflowStoreProvisioning</c> uses to keep every host in a test run sharing one pool.
	/// </param>
	/// <param name="taskHub">
	/// The hub to bind the override to. Must match a <c>TaskHubs:{taskHub}:ConnectionString</c> entry (any non-empty
	/// placeholder value) in the settings passed to this factory's constructor, so <c>Program.cs</c>'s own startup
	/// guard and <c>AddPostgreSqlWorkflowStore</c> registration loop still run for it.
	/// </param>
	/// <returns>The real base address the host is listening on.</returns>
	public Uri StartOnRealKestrelServerWithRealStore(NpgsqlDataSource dataSource, string taskHub)
	{
		_kestrelRealStoreDataSource = dataSource;
		_kestrelRealStoreTaskHub = taskHub;
		UseKestrel(0);
		StartServer();
		return ClientOptions.BaseAddress;
	}

	/// <inheritdoc/>
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		// Framework-level Microsoft.*/System.* logging (request pipelines, DI, hosting lifetime), plus per-SQL-
		// statement Npgsql.Command logging, is noise here -
		// this host's own log output is what a failing test actually needs.
		builder.ConfigureLogging(logging =>
		{
			logging.AddFilter("Microsoft", LogLevel.Warning);
			logging.AddFilter("System", LogLevel.Warning);
			logging.AddFilter("Npgsql.Command", LogLevel.Warning);

			// This test host never configures an HTTPS port - the middleware's own warning that it can't
			// determine one is expected on every request, not a signal anything is wrong.
			logging.AddFilter("Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware", LogLevel.None);
		});

		// Every request is noted before anything decides on it, so that a refusal is in the log too.
		builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new RecordingStartupFilter(_requests)));

		// Deliberately does nothing with *configuration* — see the type's remarks: anything read from
		// builder.Configuration here would arrive after the app has already read its own. Service overrides are a
		// different door and land in time; StartOnRealKestrelServer is the only caller that populates these fields.
		if (_kestrelStore is not null && _kestrelClient is not null)
		{
			FakeWorkflowStore store = _kestrelStore;
			FakeWorkflowClient client = _kestrelClient;
			string taskHub = _kestrelTaskHub!;
			IReadOnlyList<WorkflowApiExtraHub> extraHubs = _kestrelExtraHubs;
			builder.ConfigureTestServices(services =>
			{
				services.AddKeyedSingleton<IWorkflowStore>(taskHub, (_, _) => store);
				services.AddKeyedSingleton<IWorkflowClient>(taskHub, (_, _) => client);

				foreach (WorkflowApiExtraHub extra in extraHubs)
				{
					services.AddKeyedSingleton<IWorkflowStore>(extra.Name, (_, _) => extra.Store);
					services.AddKeyedSingleton<IWorkflowClient>(extra.Name, (_, _) => extra.Client);
				}
			});
		}

		if (_kestrelRealStoreDataSource is { } realStoreDataSource)
		{
			string taskHub = _kestrelRealStoreTaskHub!;
			builder.ConfigureTestServices(services => services.AddKeyedSingleton<NpgsqlDataSource>(taskHub, realStoreDataSource));
		}

		if (_kestrelSigningKey is { } signingKey)
		{
			builder.ConfigureTestServices(services => ConfigureLocalSigningKey(services, signingKey.SigningKey, signingKey.Issuer, signingKey.Audience));
		}
	}

	/// <summary>
	/// Makes the bearer scheme validate tokens against a local signing key instead of the configured authority.
	/// </summary>
	/// <remarks>
	/// Also overrides <see cref="JwtBearerOptions.ConfigurationManager"/>, not just <see cref="JwtBearerOptions.Configuration"/>.
	/// Setting <c>Configuration</c> alone is not enough: <c>AddJwtBearer</c>'s own
	/// <c>JwtBearerPostConfigureOptions.PostConfigure</c> already ran (it's registered first, while <c>Authority</c> still
	/// held the real, unreachable value from configuration) and built a
	/// live <c>ConfigurationManager</c> around it. <see cref="JwtBearerHandler"/> only builds a fresh one when
	/// <c>ConfigurationManager</c> is still <see langword="null"/> at request time, so without this override the handler
	/// keeps the framework's live one and tries a real metadata fetch against the unreachable authority on every
	/// authenticated request - failing open only after paying <see cref="JwtBearerOptions.BackchannelTimeout"/>'s default
	/// one-minute cost each time, since a failed fetch caches nothing to skip on the next call.
	/// </remarks>
	private static void ConfigureLocalSigningKey(IServiceCollection services, SecurityKey signingKey, string issuer, string audience)
		=> services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
		{
			jwt.Authority = null;
			jwt.RequireHttpsMetadata = false;
			jwt.Configuration = new OpenIdConnectConfiguration();
			jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(jwt.Configuration);
			jwt.TokenValidationParameters.ValidIssuer = issuer;
			jwt.TokenValidationParameters.ValidAudience = audience;
			jwt.TokenValidationParameters.IssuerSigningKey = signingKey;
		});

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		// The host stops first, while the variables still hold what it was configured with.
		base.Dispose(disposing);

		if (disposing)
		{
			// Newest first, so that a variable set twice ends with the value it had before the first time.
			for (int index = _appliedVariables.Count - 1; index >= 0; index--)
			{
				Environment.SetEnvironmentVariable(_appliedVariables[index].Name, _appliedVariables[index].Previous);
			}

			_appliedVariables.Clear();
		}
	}

	private sealed class RecordingStartupFilter(ConcurrentQueue<string> requests) : IStartupFilter
	{
		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
		{
			ArgumentNullException.ThrowIfNull(next);

			return app =>
			{
				_ = app.Use(async (context, nextMiddleware) =>
				{
					requests.Enqueue($"{context.Request.Method} {context.Request.PathBase}{context.Request.Path}");
					await nextMiddleware(context).ConfigureAwait(false);
				});
				next(app);
			};
		}
	}

	private void Set(string variable, string? value)
	{
		_appliedVariables.Add((variable, Environment.GetEnvironmentVariable(variable)));
		Environment.SetEnvironmentVariable(variable, value);
	}
}
