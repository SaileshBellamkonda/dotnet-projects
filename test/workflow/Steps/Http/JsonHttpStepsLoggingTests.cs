// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;
using System.Net;
using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves that a request sent by <see cref="JsonHttpSteps"/> through the client <c>AddJsonHttpSteps</c> registers writes no header or query value
/// into any log record.
/// </summary>
/// <remarks>
/// The step is built from the container, so the request passes through the handlers <c>IHttpClientFactory</c> builds; only the primary handler is
/// replaced, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpStepsLoggingTests
{
	private const string CLIENT = "orders";
	private const string AUTHORIZATION_MARKER = "marker-authorization-1";
	private const string API_KEY_MARKER = "marker-api-key-2";
	private const string QUERY_MARKER = "marker-query-3";
	private const string DEFAULT_HEADER_MARKER = "marker-default-header-4";

	private static readonly string[] _markers = [AUTHORIZATION_MARKER, API_KEY_MARKER, QUERY_MARKER, DEFAULT_HEADER_MARKER];

	/// <summary>Verifies that a plain factory client does show a header marker, so the other tests cannot pass because nothing is captured.</summary>
	[Fact]
	public async Task PlainFactoryClient_ShowsAHeaderMarkerInTheState()
	{
		using CapturingLoggerProvider logs = new();
		ServiceCollection services = CreateServices(logs, status: HttpStatusCode.OK);

		using ServiceProvider provider = services.BuildServiceProvider();
		HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("plain");
		using HttpRequestMessage message = new(HttpMethod.Get, new Uri("https://orders.test/resource"));
		message.Headers.Add("X-API-Key", API_KEY_MARKER);
		using HttpResponseMessage response = await client.SendAsync(message, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Contains(logs.Entries, entry => entry.Contains(API_KEY_MARKER, StringComparison.Ordinal));
	}

	/// <summary>Verifies that a real step with credentials in its headers and query leaves no marker, and writes the method, host and status.</summary>
	/// <param name="status">The status the primary handler answers with.</param>
	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task GetV1Async_ThroughTheRegisteredClient_WritesNoHeaderOrQueryValueInAnyRecord(HttpStatusCode status)
	{
		using CapturingLoggerProvider logs = new();
		ServiceCollection services = CreateServices(logs, status);
		_ = new RecordingStepWorkerBuilder(services).AddJsonHttpSteps(CLIENT);
		using ServiceProvider provider = services.BuildServiceProvider();
		JsonHttpSteps steps = new(
			provider.GetRequiredKeyedService<IJsonHttpClient>(CLIENT),
			provider.GetRequiredService<IJmesPathEngine>(),
			provider.GetRequiredService<ILogger<JsonHttpSteps>>(),
			meterFactory: null);
		JsonHttpRequestV1 request = new("v1/items")
		{
			Headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {AUTHORIZATION_MARKER}", ["X-API-Key"] = API_KEY_MARKER },
			Query = new Dictionary<string, string> { ["token"] = QUERY_MARKER },
		};

		_ = await Record.ExceptionAsync(() => steps.GetV1Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		foreach (string marker in _markers)
		{
			Assert.DoesNotContain(logs.Entries, entry => entry.Contains(marker, StringComparison.Ordinal));
		}

		CapturingLoggerProvider.LogRecord record = Assert.Single(logs.Records, static r => r.Category.StartsWith("System.Net.Http.HttpClient.", StringComparison.Ordinal));
		Assert.Equal($"System.Net.Http.HttpClient.{CLIENT}.Request", record.Category);
		Assert.StartsWith($"HTTP GET https://orders.test/v1/items returned {(int)status} after", record.Message, StringComparison.Ordinal);
	}

	private static ServiceCollection CreateServices(CapturingLoggerProvider logs, HttpStatusCode status)
	{
		ServiceCollection services = [];
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		_ = services.AddHttpClient(CLIENT, client =>
			{
				client.BaseAddress = new Uri("https://orders.test/");
				client.DefaultRequestHeaders.Add("X-Default-Marker", DEFAULT_HEADER_MARKER);
			})
			.ConfigurePrimaryHttpMessageHandler(() => new StatusHandler(status));
		_ = services.AddHttpClient("plain").ConfigurePrimaryHttpMessageHandler(() => new StatusHandler(status));
		return services;
	}

	private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request, Content = new StringContent("{}", Encoding.UTF8, "application/json") });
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
