// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves that a send through the registered client writes the secret path of the webhook URL into no log category.
/// </summary>
/// <remarks>
/// The service is resolved from the container, so the request passes through the handlers <c>IHttpClientFactory</c> builds;
/// only the primary handler is replaced, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusWebhookClientLoggingTests
{
	private const string KEY = "probe";
	private const string TOKEN = "S3cretPathToken0123456789";
	private const string URL = "https://hooks.contoso.example.test/services/T000/B000/" + TOKEN;

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_ThroughTheRegisteredClient_LogsThePathTokenInNoCategory(HttpStatusCode status)
	{
		using CapturingLoggerProvider logs = new();
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		services.AddOpsRotaPlusWebhook(KEY, static options => options.AllowedHosts.Add("hooks.contoso.example.test"));
		services.AddHttpClient(KEY).ConfigurePrimaryHttpMessageHandler(() => new StatusHandler(status));

		using ServiceProvider provider = services.BuildServiceProvider();
		IOpsRotaPlusWebhookNotificationService service = provider.GetRequiredKeyedService<IOpsRotaPlusWebhookNotificationService>(KEY);

		Exception? failure = await Record.ExceptionAsync(
			() => service.SendWebhookAsync(URL, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(status != HttpStatusCode.OK, failure is not null);
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request });
	}

	/// <summary>Keeps the text of every message, structured value, scope and exception of every category.</summary>
	private sealed class CapturingLoggerProvider : ILoggerProvider
	{
		private readonly ConcurrentQueue<string> _entries = new();

		public IReadOnlyCollection<string> Entries => _entries;

		public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries);

		public void Dispose()
		{
		}

		private sealed class CapturingLogger(string category, ConcurrentQueue<string> entries) : ILogger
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
				entries.Enqueue($"{category}: {formatter(state, exception)} {exception}");
				Add("state", state);
			}

			private void Add(string kind, object? state)
			{
				entries.Enqueue($"{category} {kind}: {state}");
				if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
				{
					foreach (KeyValuePair<string, object?> pair in pairs)
					{
						entries.Enqueue($"{category} {kind}: {pair.Key}={pair.Value}");
					}
				}
			}
		}
	}
}
