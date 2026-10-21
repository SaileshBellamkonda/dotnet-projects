// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves that a send through the registered client writes the bot token into no log category.
/// </summary>
/// <remarks>
/// The service is resolved from the container, so the request passes through the handlers <c>IHttpClientFactory</c> builds;
/// only the primary handler is replaced, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSlackClientLoggingTests
{
	private const string KEY = "probe";
	private const string TOKEN = "xoxb-S3cretBotToken0123456789";

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_ThroughTheRegisteredClient_LogsTheBotTokenInNoCategory(HttpStatusCode status)
	{
		using CapturingLoggerProvider logs = new();
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		services.AddOpsRotaPlusSlack(KEY);
		services.Configure<OpsRotaPlusSlackOptions>(KEY, static options => options.BotToken = TOKEN);
		services.AddHttpClient(KEY).ConfigurePrimaryHttpMessageHandler(() => new StatusHandler(status));

		using ServiceProvider provider = services.BuildServiceProvider();
		IOpsRotaPlusSlackNotificationService service = provider.GetRequiredKeyedService<IOpsRotaPlusSlackNotificationService>(KEY);

		Exception? failure = await Record.ExceptionAsync(
			() => service.SendSlackMessageAsync("C0123", "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(status != HttpStatusCode.OK, failure is not null);
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(TOKEN, StringComparison.Ordinal));
		// The client is meant to write no factory line at all, not even the method, host and status of the safe logger
		Assert.DoesNotContain(logs.Entries, entry => entry.StartsWith("System.Net.Http.HttpClient.", StringComparison.Ordinal));
	}

	private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request, Content = new StringContent("{\"ok\":true}") });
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
						// A header is logged as a list of its values, which would print as the name of its type
						object? value = pair.Value is IEnumerable<string> many ? string.Join(",", many) : pair.Value;
						entries.Enqueue($"{category} {kind}: {pair.Key}={value}");
					}
				}
			}
		}
	}
}
