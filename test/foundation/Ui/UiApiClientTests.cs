// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui;

/// <summary>
/// Covers the clients that <c>AddUiApiClient</c> registers: which credential a request carries, and which requests
/// carry none.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiApiClientTests
{
	private static readonly Uri _items = new("items", UriKind.Relative);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TwoScopes_SendTheirOwnCredentials()
	{
		using RecordingHandler network = new();
		using ServiceProvider provider = Host(network).BuildServiceProvider(validateScopes: true);
		using IServiceScope first = SignedIn(provider, "alice");
		using IServiceScope second = SignedIn(provider, "bob");

		await GetAsync(first, _items).ConfigureAwait(true);
		await GetAsync(second, _items).ConfigureAwait(true);
		await GetAsync(first, _items).ConfigureAwait(true);

		Assert.Equal(["Bearer alice", "Bearer bob", "Bearer alice"], network.Requests.Select(static request => request.Authorization));
		Assert.All(network.Requests, static request => Assert.Equal("https://orders.test/api/items", request.Target));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RequestsThatLeaveTheBaseAddress_CarryNoCredential()
	{
		using RecordingHandler network = new();
		using ServiceProvider provider = Host(network).BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = SignedIn(provider, "alice");
		string[] elsewhere =
		[
			"https://elsewhere.test/api/items",
			"https://orders.test.elsewhere.test/api/items",
			"http://orders.test/api/items",
			"https://orders.test:8443/api/items",
			"https://orders.test/apiary/items",
			"https://orders.test/api/../items",
		];

		foreach (string address in elsewhere)
		{
			await GetAsync(scope, new Uri(address)).ConfigureAwait(true);
		}

		Assert.Equal(elsewhere.Length, network.Requests.Count);
		Assert.All(network.Requests, static request => Assert.Null(request.Authorization));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheUserHasToSignInAgain_NothingIsSent()
	{
		using RecordingHandler network = new();
		using ServiceProvider provider = Host(network).BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = provider.CreateScope();
		scope.ServiceProvider.GetRequiredService<Session>().Answer = ApiCredentialResult.RequiresSignIn;

		HttpStatusCode status = await GetAsync(scope, _items).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, status);
		Assert.Empty(network.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABaseAddressConfiguredLater_ReplacesTheServersAndReceivesTheCredential()
	{
		using RecordingHandler network = new();
		ServiceCollection services = Host(network);
		services.AddHttpClient("orders").ConfigureHttpClient(static client => client.BaseAddress = new Uri("https://host.test/_api/orders"));
		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = SignedIn(provider, "alice");

		await GetAsync(scope, _items).ConfigureAwait(true);

		(string? target, string? authorization) = Assert.Single(network.Requests);
		Assert.Equal("https://host.test/_api/orders/items", target);
		Assert.Equal("Bearer alice", authorization);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiWithoutABaseAddress_FailsWhenItsClientIsResolved()
	{
		ServiceCollection services = new();
		services.AddScoped<Session>();
		services.AddScoped<IApiCredentialProvider>(static provider => provider.GetRequiredService<Session>());
		services.AddUiApiClient(new UiDownstreamApi("orders"), static (http, _) => new OrdersClient(http));
		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = provider.CreateScope();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<OrdersClient>());

		Assert.Contains("no base address", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientsOfOneApi_ShareItsRegistrationAndMayNotDescribeItDifferently()
	{
		using RecordingHandler network = new();
		ServiceCollection services = Host(network);
		services.AddUiApiClient(Orders(), static (http, _) => new ReportsClient(http));

		Assert.Throws<InvalidOperationException>(() => services.AddUiApiClient(
			new UiDownstreamApi("orders") { ServerBaseAddress = new Uri("https://elsewhere.test/") },
			static (http, _) => new ReportsClient(http)));

		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = provider.CreateScope();
		Assert.Single(provider.GetServices<UiDownstreamApi>());
		Assert.Same(
			scope.ServiceProvider.GetRequiredService<OrdersClient>().Http,
			scope.ServiceProvider.GetRequiredService<ReportsClient>().Http);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The factory owns the handler.")]
	public void ThePooledPipeline_RenewsConnectionsAndNeitherRedirectsNorKeepsCookies()
	{
		ServiceCollection services = new();
		services.AddUiApiClient(Orders(), static (http, _) => new OrdersClient(http));
		using ServiceProvider provider = services.BuildServiceProvider();

		HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("orders");

		while (handler is DelegatingHandler { InnerHandler: { } inner })
		{
			handler = inner;
		}

		SocketsHttpHandler primary = Assert.IsType<SocketsHttpHandler>(handler);
		Assert.Equal(TimeSpan.FromMinutes(2), primary.PooledConnectionLifetime);
		Assert.False(primary.AllowAutoRedirect);
		Assert.False(primary.UseCookies);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACredentialThatTimesOut_FailsTheCallAsServiceUnavailable()
	{
		using RecordingHandler network = new();
		using ServiceProvider provider = Host(network).BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = SignedIn(provider, "alice");
		scope.ServiceProvider.GetRequiredService<Session>().Failure = new TimeoutException("The identity provider did not answer.");

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => GetAsync(scope, _items)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
		Assert.IsType<TimeoutException>(error.InnerException);
		Assert.Empty(network.Requests);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignedInUsersToken_IsInNoRecord(HttpStatusCode status)
	{
		using CapturingLoggerProvider logs = new();
		using RecordingHandler network = new() { Status = status };
		using ServiceProvider provider = Host(network, logs).BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = SignedIn(provider, TOKEN);

		HttpStatusCode answered = await GetAsync(scope, new Uri("items?code=query-secret", UriKind.Relative)).ConfigureAwait(true);

		Assert.Equal(status, answered);
		Assert.Equal($"Bearer {TOKEN}", Assert.Single(network.Requests).Authorization);
		Assert.DoesNotContain(logs.Entries, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
		Assert.DoesNotContain(logs.Entries, static entry => entry.Contains("query-secret", StringComparison.Ordinal));
		CapturingLoggerProvider.LogRecord record = Assert.Single(logs.Records, static r => r.Category.StartsWith("System.Net.Http.HttpClient.", StringComparison.Ordinal));
		Assert.Equal("System.Net.Http.HttpClient.orders.Request", record.Category);
		Assert.StartsWith($"HTTP GET https://orders.test/api/items returned {(int)status} after", record.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostsOptOut_SurvivesASecondClientOfTheSameApi_AndRestoresTheDefaultRecords()
	{
		using CapturingLoggerProvider logs = new();
		using RecordingHandler network = new();
		ServiceCollection services = Host(network, logs, static builder => builder.AddDefaultLogger());
		services.AddUiApiClient(Orders(), static (http, _) => new ReportsClient(http));
		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope scope = SignedIn(provider, TOKEN);

		await GetAsync(scope, _items).ConfigureAwait(true);

		// Also the control of the test above: the default records of the factory do carry the token in their state
		Assert.Contains(logs.Entries, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
		Assert.Contains(logs.Records, static record => record.Category.EndsWith(".ClientHandler", StringComparison.Ordinal));
	}

	private const string TOKEN = "marker-user-token-7";

	private static UiDownstreamApi Orders() => new("orders") { ServerBaseAddress = new Uri("https://orders.test/api") };

	/// <summary>A host with one API, whose network is a recorder and whose credential each scope sets for itself.</summary>
	private static ServiceCollection Host(RecordingHandler network, CapturingLoggerProvider? logs = null, Action<IHttpClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		if (logs is not null)
		{
			services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		}

		services.AddScoped<Session>();
		services.AddScoped<IApiCredentialProvider>(static provider => provider.GetRequiredService<Session>());
		IHttpClientBuilder builder = services
			.AddUiApiClient(Orders(), static (http, _) => new OrdersClient(http))
			.ConfigurePrimaryHttpMessageHandler(() => network);
		configure?.Invoke(builder);

		return services;
	}

	private static IServiceScope SignedIn(ServiceProvider provider, string user)
	{
		IServiceScope scope = provider.CreateScope();
		scope.ServiceProvider.GetRequiredService<Session>().Answer =
			ApiCredentialResult.FromCredential(new ApiCredential("Authorization", $"Bearer {user}"));

		return scope;
	}

	private static async Task<HttpStatusCode> GetAsync(IServiceScope scope, Uri target)
	{
		HttpClient http = scope.ServiceProvider.GetRequiredService<OrdersClient>().Http;
		using HttpResponseMessage response = await http.GetAsync(target, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		return response.StatusCode;
	}

	private sealed class OrdersClient(HttpClient http)
	{
		public HttpClient Http { get; } = http;
	}

	private sealed class ReportsClient(HttpClient http)
	{
		public HttpClient Http { get; } = http;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
	private sealed class Session : IApiCredentialProvider
	{
		public ApiCredentialResult Answer { get; set; } = ApiCredentialResult.None;

		public Exception? Failure { get; set; }

		public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
			=> Failure is null ? ValueTask.FromResult(Answer) : ValueTask.FromException<ApiCredentialResult>(Failure);
	}

	private sealed class RecordingHandler : HttpMessageHandler
	{
		public List<(string? Target, string? Authorization)> Requests { get; } = [];

		public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add((request.RequestUri?.AbsoluteUri, request.Headers.Authorization?.ToString()));

			return Task.FromResult(new HttpResponseMessage(Status) { RequestMessage = request });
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
