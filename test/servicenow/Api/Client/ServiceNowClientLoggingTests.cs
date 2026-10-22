// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;

using GoldBull.ServiceNow.Api.Client.TestFixtures;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Proves that a request sent through any of the four <c>AddServiceNow*ApiClient</c> registrations leaves no credential and no query value in a
/// log record, retries included.
/// </summary>
/// <remarks>
/// The clients are resolved from the container, so the request passes through the handlers <see cref="IHttpClientFactory"/> builds, the retry
/// handler among them; only the primary handler is replaced, so nothing leaves the process. The credential is a default header of the named
/// client, as a host sets it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowClientLoggingTests
{
	private const string CLIENT_NAME = "sn";
	private const string KEY = "sn-key";
	private const string OTHER_KEY = "sn-other";
	private const string AUTHORIZATION_MARKER = "marker-authorization-1";
	private const string QUERY_MARKER = "marker-query-2";
	private const string TABLE_ADDRESS = "https://servicenow.example.test/api/now/table/incident/abc";

	/// <summary>Verifies that a plain factory client does show the header marker, so the other tests cannot pass because nothing is captured.</summary>
	[Fact]
	public async Task PlainFactoryClient_ShowsTheHeaderMarkerInTheState()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Ok);
		ServiceCollection services = [];
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		_ = services.AddHttpClient("plain", client => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AUTHORIZATION_MARKER))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		using ServiceProvider provider = services.BuildServiceProvider();

		using HttpResponseMessage response = await provider.GetRequiredService<IHttpClientFactory>().CreateClient("plain")
			.GetAsync(new Uri("https://servicenow.example.test/x"), TestContext.Current.CancellationToken);

		Assert.Contains(logs.Entries, entry => entry.Contains(AUTHORIZATION_MARKER, StringComparison.Ordinal));
	}

	/// <summary>Verifies the table client: a GET with a query value that is retried after a 503.</summary>
	[Fact]
	public async Task TableClient_WithA503Retry_WritesNoCredentialAndNoQueryValue()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), ScriptedStep.Ok);
		using ServiceProvider provider = Build(logs, handler, services => services.AddServiceNowTableApiClient(KEY, CLIENT_NAME));

		using ApiResponse<JsonObject> response = await provider.GetRequiredKeyedService<IServiceNowTableApiClient>(KEY)
			.GetAsync<JsonObject>("incident", "abc", new ServiceNowParms { View = QUERY_MARKER }, TestContext.Current.CancellationToken);

		Assert.True(response.IsSuccessStatusCode);
		AssertSafe(logs, handler, "GET", TABLE_ADDRESS, 503, 200);
	}

	/// <summary>Verifies the unified client, which carries the table operations, the same way.</summary>
	[Fact]
	public async Task UnifiedClient_WithA503Retry_WritesNoCredentialAndNoQueryValue()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), ScriptedStep.Ok);
		using ServiceProvider provider = Build(logs, handler, services => services.AddServiceNowApiClient(KEY, CLIENT_NAME));

		using ApiResponse<JsonObject> response = await provider.GetRequiredKeyedService<IServiceNowApiClient>(KEY)
			.GetAsync<JsonObject>("incident", "abc", new ServiceNowParms { View = QUERY_MARKER }, TestContext.Current.CancellationToken);

		Assert.True(response.IsSuccessStatusCode);
		AssertSafe(logs, handler, "GET", TABLE_ADDRESS, 503, 200);
	}

	/// <summary>Verifies the import set client: a GET retried after a 503.</summary>
	[Fact]
	public async Task ImportClient_WithA503Retry_WritesNoCredential()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), ScriptedStep.OkImport);
		using ServiceProvider provider = Build(logs, handler, services => services.AddServiceNowImportApiClient(KEY, CLIENT_NAME));

		using ApiResponse<ServiceNowImportSetResponse> response = await provider.GetRequiredKeyedService<IServiceNowImportApiClient>(KEY)
			.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		Assert.True(response.IsSuccessStatusCode);
		AssertSafe(logs, handler, "GET", "https://servicenow.example.test/api/now/import/u_import/abc", 503, 200);
	}

	/// <summary>Verifies the attachment client: an upload is replayed on a 429 only, a POST is not replayed after a 503.</summary>
	[Fact]
	public async Task AttachmentClient_WithA429Retry_WritesNoCredential()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.TooManyRequests), ScriptedStep.Ok);
		using ServiceProvider provider = Build(logs, handler, services => services.AddServiceNowAttachmentApiClient(KEY, CLIENT_NAME));
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		using ApiResponse<ServiceNowAttachmentInfo> response = await provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(KEY)
			.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		Assert.True(response.IsSuccessStatusCode);
		AssertSafe(logs, handler, "POST", "https://servicenow.example.test/api/now/attachment/upload", 429, 200);
	}

	/// <summary>Verifies two registrations that share one client name: the safe logger is installed once, so each request writes one record per attempt.</summary>
	[Fact]
	public async Task TwoRegistrationsSharingAClientName_WriteOneRecordPerAttempt()
	{
		using CapturingLoggerProvider logs = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), ScriptedStep.Ok);
		using ServiceProvider provider = Build(logs, handler, services =>
		{
			services.AddServiceNowTableApiClient(KEY, CLIENT_NAME);
			services.AddServiceNowImportApiClient(OTHER_KEY, CLIENT_NAME);
		});

		using ApiResponse<JsonObject> response = await provider.GetRequiredKeyedService<IServiceNowTableApiClient>(KEY)
			.GetAsync<JsonObject>("incident", "abc", new ServiceNowParms { View = QUERY_MARKER }, TestContext.Current.CancellationToken);

		Assert.True(response.IsSuccessStatusCode);
		AssertSafe(logs, handler, "GET", TABLE_ADDRESS, 503, 200);
	}

	private static ServiceProvider Build(CapturingLoggerProvider logs, ScriptedHttpMessageHandler handler, Action<IServiceCollection> register) =>
		RetryTestHost.Build(
			CLIENT_NAME,
			handler,
			services =>
			{
				services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));

				// The host's credential, a default header of the named client
				_ = services.AddHttpClient(CLIENT_NAME, client => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AUTHORIZATION_MARKER));
				register(services);
			});

	private static void AssertSafe(CapturingLoggerProvider logs, ScriptedHttpMessageHandler handler, string method, string address, params int[] statuses)
	{
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(AUTHORIZATION_MARKER, StringComparison.Ordinal));
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(QUERY_MARKER, StringComparison.Ordinal));

		// One record per attempt, in the category of the named client, and no other factory category
		string[] factoryRecords = [.. logs.Records.Where(static r => r.Category.StartsWith("System.Net.Http.HttpClient.", StringComparison.Ordinal)).Select(static r => $"{r.Category}|{r.Message}")];
		Assert.Equal(handler.CallCount, factoryRecords.Length);
		Assert.Equal(statuses.Length, factoryRecords.Length);
		for (int i = 0; i < statuses.Length; i++)
		{
			Assert.StartsWith($"System.Net.Http.HttpClient.{CLIENT_NAME}.Request|HTTP {method} {address} returned {statuses[i]} after", factoryRecords[i], StringComparison.Ordinal);
		}
	}

	/// <summary>Keeps the text of every message, structured value (lists flattened), scope and exception of every category.</summary>
	private sealed class CapturingLoggerProvider : ILoggerProvider
	{
		private readonly ConcurrentQueue<string> _entries = new();
		private readonly ConcurrentQueue<LogRecord> _records = new();

		public IReadOnlyCollection<string> Entries => _entries;

		public IReadOnlyCollection<LogRecord> Records => _records;

		public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries, _records);

		public void Dispose()
		{
		}

		internal sealed record LogRecord(string Category, LogLevel Level, string Message);

		private sealed class CapturingLogger(string category, ConcurrentQueue<string> entries, ConcurrentQueue<LogRecord> records) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull
			{
				Add("scope", state);
				return null;
			}

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			{
				string message = formatter(state, exception);
				records.Enqueue(new LogRecord(category, logLevel, message));
				entries.Enqueue($"{category}: {message} {exception}");
				Add("state", state);
			}

			private void Add(string kind, object? state)
			{
				entries.Enqueue($"{category} {kind}: {state}");
				if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
				{
					foreach (KeyValuePair<string, object?> pair in pairs)
					{
						entries.Enqueue($"{category} {kind}: {pair.Key}={Flatten(pair.Value)}");
					}
				}
			}

			private static string? Flatten(object? value) => value switch
			{
				null => null,
				string text => text,
				IEnumerable many => string.Join(",", many.Cast<object?>().Select(Flatten)),
				_ => value.ToString(),
			};
		}
	}
}
