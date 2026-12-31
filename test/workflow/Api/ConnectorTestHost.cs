// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Rest;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>One log entry the host wrote.</summary>
internal sealed record ConnectorLog(string Category, LogLevel Level, string Message, IReadOnlyDictionary<string, string?> State)
{
	/// <summary>Gets a value of the entry's template, or <see langword="null"/>.</summary>
	public string? this[string name] => State.GetValueOrDefault(name);
}

/// <summary>Keeps every log entry of a host.</summary>
internal sealed class ConnectorLogs : ILoggerProvider
{
	private readonly ConcurrentQueue<ConnectorLog> _entries = new();

	/// <summary>Gets the entries, oldest first.</summary>
	public IReadOnlyList<ConnectorLog> Entries => [.. _entries];

	public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _entries);

	public void Dispose()
	{
	}

	private sealed class Capture(string category, ConcurrentQueue<ConnectorLog> entries) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			Dictionary<string, string?> values = new(StringComparer.Ordinal);
			if (state is IReadOnlyList<KeyValuePair<string, object?>> pairs)
			{
				foreach ((string name, object? value) in pairs)
				{
					values[name] = Convert.ToString(value, CultureInfo.InvariantCulture);
				}
			}

			entries.Enqueue(new ConnectorLog(category, logLevel, formatter(state, exception) + exception, values));
		}
	}
}

/// <summary>A clock that stands where a test puts it, for the store's heartbeats. It runs no timers.</summary>
internal sealed class StoreClock : TimeProvider
{
	private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

	public override DateTimeOffset GetUtcNow() => _now;

	public void Advance(TimeSpan time) => _now += time;
}

/// <summary>An answer of the API.</summary>
internal sealed record ConnectorAnswer(HttpStatusCode Status, string Body, Uri? Location)
{
	public JsonElement Json => JsonElement.Parse(Body);

	/// <summary>Gets the detail of a problem answer, or an empty text.</summary>
	public string Detail => Status >= HttpStatusCode.BadRequest && Body.Length > 0 && Json.TryGetProperty("detail", out JsonElement detail)
		? detail.GetString() ?? string.Empty
		: string.Empty;
}

/// <summary>
/// A secured API host that maps the connector routes over a real in-memory store, with the real validator and importer,
/// a recording workflow client and captured logs.
/// </summary>
internal sealed class ConnectorTestHost : IDisposable
{
	public const string PUBLISHER_KEY = "static-connector-publisher-key";
	public const string READER_KEY = "static-connector-reader-key-000";
	public const string WORKER_KEY = "static-connector-worker-key-000";
	public const string OTHER_HUB_KEY = "static-connector-other-hub-key";

	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	private readonly WorkflowApiFactory _factory;
	private readonly WebApplicationFactory<Program> _host;
	private readonly SecurityKey _signingKey = JwtTestTokenFactory.CreateSigningKey();
	private readonly ServiceProvider? _storeServices;
	private int _workers;

	/// <summary>The scopes of a caller who may do everything with connectors.</summary>
	public static readonly string[] Publisher =
	[
		Security.WorkflowApiPolicies.CONNECTORS_READ,
		Security.WorkflowApiPolicies.CONNECTORS_PUBLISH,
		Security.WorkflowApiPolicies.WORKFLOWS_CREATE,
	];

	public ConnectorTestHost(
		IWorkflowStore? store = null,
		FakeWorkflowNameAuthorizer? authorizer = null,
		bool connectors = true,
		bool publishing = true,
		bool registerServices = true,
		Dictionary<string, string?>? extraSettings = null,
		IWorkflowFairnessKeyResolver? fairnessKeys = null)
	{
		_storeServices = store is null
			? new ServiceCollection()
				.AddSingleton<TimeProvider>(Clock)
				.AddInMemoryWorkflowStore(options => options.HubName = "default")
				.BuildServiceProvider()
			: null;
		// The provider is built whenever no store is passed.
		Store = store ?? _storeServices!.GetRequiredService<IWorkflowStore>();

		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableConnectors"] = connectors ? "true" : "false";
		settings["WorkflowApi:EnableConnectorPublishing"] = publishing ? "true" : "false";
		settings["WorkflowApi:EnableStore"] = "true";
		AddKey(settings, 0, PUBLISHER_KEY, string.Join(' ', Publisher), hub: null);
		AddKey(settings, 1, READER_KEY, Security.WorkflowApiPolicies.CONNECTORS_READ, hub: null);
		AddKey(settings, 2, WORKER_KEY, Security.WorkflowApiPolicies.STORE, hub: null);
		AddKey(settings, 3, OTHER_HUB_KEY, string.Join(' ', Publisher), hub: "other");
		foreach ((string name, string? value) in extraSettings ?? [])
		{
			settings[name] = value;
		}

		_factory = new WorkflowApiFactory(settings);
		_host = _factory.WithLocalJwtSigningKey(_signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => Store);
			services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => Client);
			services.AddSingleton<ILoggerProvider>(Logs);
			if (authorizer is not null)
			{
				services.AddSingleton<IWorkflowNameAuthorizer>(authorizer);
			}

			if (fairnessKeys is not null)
			{
				services.AddSingleton(fairnessKeys);
			}

			if (registerServices)
			{
				services.AddRestConnectorPublishing().AddOpenApiConnectorImport();
			}
			else
			{
				// The sample host registers both, so a host without them has to take them out.
				services.RemoveAll<IWorkflowConnectorValidator>();
				services.RemoveAll<IWorkflowConnectorImporter>();
			}
		});

		// The factory hands its settings over in environment variables, so the host is built before another one sets its own.
		_ = _host.Services;
	}

	public IWorkflowStore Store { get; }

	public IWorkflowConnectorPublishingStore Connectors => (IWorkflowConnectorPublishingStore)Store;

	public StoreClock Clock { get; } = new();

	public FakeWorkflowClient Client { get; } = new();

	public ConnectorLogs Logs { get; } = new();

	/// <summary>Gets the audit entries the connector routes wrote.</summary>
	public IReadOnlyList<ConnectorLog> Audit => [.. Logs.Entries.Where(static entry => entry.Category == "GoldBull.Workflow.Api.Connectors")];

	/// <summary>Builds a connector document with a <c>get</c> and a <c>create</c> operation.</summary>
	public static string Document(string name = "crm", int version = 1, Action<JsonObject>? change = null)
	{
		JsonObject document = new()
		{
			["format"] = 1,
			["name"] = name,
			["version"] = version,
			["connectionType"] = "http",
			["operations"] = new JsonObject
			{
				["get"] = new JsonObject
				{
					["method"] = "GET",
					["path"] = "things/{id}",
					["input"] = JsonNode.Parse("""{"type":"object","properties":{"id":{"type":"string"}},"required":["id"]}"""),
				},
				["create"] = new JsonObject { ["method"] = "POST", ["path"] = "things" },
			},
		};
		change?.Invoke(document);
		return document.ToJsonString();
	}

	/// <summary>Registers a worker of the hub.</summary>
	/// <param name="key">Its service key.</param>
	/// <param name="connectors">Whether it runs published connectors.</param>
	/// <param name="steps">Further steps it registers.</param>
	/// <param name="stale">Whether it has gone silent.</param>
	public async Task AddWorkerAsync(string? key = null, bool connectors = true, IReadOnlyList<WorkflowStepDescriptor>? steps = null, bool stale = false)
	{
		string prefix = key is null ? string.Empty : $"{key}/";
		WorkflowDefinitionDescriptor definition = new()
		{
			Kind = WorkflowDefinitionKind.Workflow,
			Name = connectors ? prefix + WorkflowPublishedSteps.TEST_WORKFLOW_NAME : prefix + "Order",
			Version = WorkflowPublishedSteps.TEST_WORKFLOW_VERSION,
		};
		await ((IWorkflowWorkerRegistry)Store).RegisterWorkerAsync(
			new WorkflowWorkerRegistration
			{
				WorkerId = $"worker-{++_workers}",
				HeartbeatInterval = stale ? TimeSpan.FromSeconds(1) : TimeSpan.FromHours(20),
				Definitions = [definition],
				Steps = steps ?? [],
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (stale)
		{
			Clock.Advance(TimeSpan.FromMinutes(1));
		}
	}

	/// <summary>Publishes a document through the store, past the API.</summary>
	public Task<WorkflowConnectorVersion> SeedAsync(string name = "crm", int version = 1, string? document = null)
		=> Connectors.PublishConnectorAsync(
			new WorkflowConnectorPublication
			{
				Name = name,
				Version = version,
				Document = document ?? Document(name, version),
				StepCount = 2,
				SchemaBytes = 100,
				MaxActiveSteps = 1000,
				MaxActiveSchemaBytes = 1000000,
			},
			"seed",
			TestContext.Current.CancellationToken);

	public async Task<WorkflowConnectorVersion?> StoredAsync(string name = "crm", int version = 1)
		=> await Connectors.GetConnectorAsync(name, version, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);

	/// <summary>Sends a request as a caller with a token of some scopes, or with an API key.</summary>
	/// <param name="method">The method.</param>
	/// <param name="route">The route after <c>/v1/api/</c>.</param>
	/// <param name="scopes">The scopes of the token; ignored with a key.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <param name="apiKey">The API key to send instead of a token.</param>
	/// <param name="hubs">The hubs of the token.</param>
	/// <param name="raw">The body as bytes, instead of <paramref name="body"/>.</param>
	public async Task<ConnectorAnswer> SendAsync(
		HttpMethod method, string route, IReadOnlyList<string>? scopes = null, string? body = null, string? apiKey = null, IReadOnlyList<string>? hubs = null, byte[]? raw = null)
	{
		using HttpClient client = _host.CreateClient();
		using HttpRequestMessage request = new(method, new Uri($"/v1/api/{route}", UriKind.Relative));
		if (apiKey is not null)
		{
			request.Headers.Add("X-API-Key", apiKey);
		}
		else
		{
			request.Headers.Authorization = new AuthenticationHeaderValue(
				"Bearer", JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, scopes ?? Publisher, hubs));
		}

		if (raw is not null || body is not null)
		{
			request.Content = new ByteArrayContent(raw ?? Encoding.UTF8.GetBytes(body!));
			request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
		}

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return new ConnectorAnswer(
			response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false), response.Headers.Location);
	}

	/// <summary>A connector API client that calls this host with a token of every connector scope.</summary>
	public (HttpClient Http, IWorkflowConnectorApiClient Api) CreateApiClient()
	{
		HttpClient http = _host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(_signingKey, ISSUER, AUDIENCE, Publisher));
		return (http, WorkflowApiClientFactory.CreateConnectors(http));
	}

	public void Dispose()
	{
		_host.Dispose();
		_factory.Dispose();
		// The in-memory store can only be disposed asynchronously.
		_storeServices?.DisposeAsync().AsTask().GetAwaiter().GetResult();
	}

	private static void AddKey(Dictionary<string, string?> settings, int index, string key, string scopes, string? hub)
	{
		settings[$"WorkflowApi:Authentication:ApiKeys:{index}:Key"] = key;
		settings[$"WorkflowApi:Authentication:ApiKeys:{index}:Scopes"] = scopes;
		if (hub is not null)
		{
			settings[$"WorkflowApi:Authentication:ApiKeys:{index}:HubNames:0"] = hub;
		}
	}
}
