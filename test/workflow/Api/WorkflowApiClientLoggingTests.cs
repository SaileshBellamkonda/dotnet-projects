// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A bearer token that a caller of the workflow API clients attaches reaches no log record: the registrations keep none of the
/// loggers of <see cref="IHttpClientFactory"/>.
/// </summary>
/// <remarks>The client is built by the factory, so the request passes through the handlers of the registration; only the primary handler is replaced.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowApiClientLoggingTests
{
	private const string MARKER = "marker-bearer-token-4711";

	private static readonly Uri _baseAddress = new("https://api.example.test/");

	[Theory]
	[InlineData(nameof(IWorkflowApiClient))]
	[InlineData(nameof(IWorkflowAdminApiClient))]
	[InlineData(nameof(IWorkflowApprovalApiClient))]
	public async Task TheRegistration_WritesTheTokenToNoRecord(string client)
	{
		using Capture logs = new();

		await SendAsync(client, logs, static _ => { }).ConfigureAwait(true);

		Assert.DoesNotContain(logs.Entries, static entry => entry.Contains(MARKER, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(nameof(IWorkflowApiClient))]
	[InlineData(nameof(IWorkflowAdminApiClient))]
	[InlineData(nameof(IWorkflowApprovalApiClient))]
	public async Task ADefaultLoggerAddedBack_WritesTheTokenAtTrace(string client)
	{
		// The control: without it the test above could pass because nothing is written at all
		using Capture logs = new();

		await SendAsync(client, logs, static builder => builder.AddDefaultLogger()).ConfigureAwait(true);

		Assert.Contains(logs.Entries, static entry => entry.Contains(MARKER, StringComparison.Ordinal));
	}

	private static async Task SendAsync(string client, Capture logs, Action<IHttpClientBuilder> configure)
	{
		ServiceCollection services = new();
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		static void Authorize(HttpClient http) => http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MARKER);
		IHttpClientBuilder registration = client switch
		{
			nameof(IWorkflowApiClient) => services.AddWorkflowApiClient(_baseAddress, Authorize),
			nameof(IWorkflowAdminApiClient) => services.AddWorkflowAdminApiClient(_baseAddress, Authorize),
			_ => services.AddWorkflowApprovalApiClient(_baseAddress, Authorize),
		};
		using OkHandler handler = new();
		registration.ConfigurePrimaryHttpMessageHandler(() => handler);
		configure(registration);

		using ServiceProvider provider = services.BuildServiceProvider();
		using HttpClient http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(registration.Name);
		using HttpResponseMessage response = await http.GetAsync(new Uri("probe", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(MARKER, handler.Token);
	}

	private sealed class OkHandler : HttpMessageHandler
	{
		public string? Token { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Token = request.Headers.Authorization?.Parameter;
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
		}
	}

	/// <summary>Keeps the message and every structured value of every record and scope, at every level.</summary>
	private sealed class Capture : ILoggerProvider, ILogger
	{
		private readonly ConcurrentQueue<string> _entries = new();

		public IReadOnlyCollection<string> Entries => _entries;

		public ILogger CreateLogger(string categoryName) => this;

		public void Dispose()
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			Add(state);
			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			_entries.Enqueue($"{formatter(state, exception)} {exception}");
			Add(state);
		}

		private void Add(object? state)
		{
			_entries.Enqueue($"{state}");
			if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
			{
				foreach (KeyValuePair<string, object?> pair in pairs)
				{
					// A header is logged as the list of its values.
					_entries.Enqueue($"{pair.Key}={(pair.Value is IEnumerable many and not string ? string.Join(',', many.Cast<object?>()) : pair.Value)}");
				}
			}
		}
	}
}
