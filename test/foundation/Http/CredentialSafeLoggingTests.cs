// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>
/// Tests <see cref="CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>: a credential in any position of a request or
/// response reaches no log record, and the opt-out brings the default records back.
/// </summary>
/// <remarks>
/// The client is resolved from the container, so the request passes through the handlers <see cref="IHttpClientFactory"/> builds;
/// only the primary handler is replaced, so nothing leaves the process. Every position carries its own marker.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CredentialSafeLoggingTests
{
	private const string CLIENT = "probe";
	private const string HOST = "api.example.test";
	private const string PATH = "/v1/items";

	private const string DEFAULT_HEADER_MARKER = "marker-default-header-1";
	private const string REQUEST_HEADER_MARKER = "marker-request-header-2";
	private const string HANDLER_HEADER_MARKER = "marker-handler-header-3";
	private const string QUERY_MARKER = "marker-query-4";
	private const string USER_INFO_MARKER = "marker-user-5";
	private const string PASSWORD_MARKER = "marker-password-6";
	private const string SET_COOKIE_MARKER = "marker-set-cookie-7";
	private const string LOCATION_MARKER = "marker-location-8";
	private const string EXCEPTION_MARKER = "marker-exception-message-9";

	private static readonly string[] _markers =
	[
		DEFAULT_HEADER_MARKER,
		REQUEST_HEADER_MARKER,
		HANDLER_HEADER_MARKER,
		QUERY_MARKER,
		USER_INFO_MARKER,
		PASSWORD_MARKER,
		SET_COOKIE_MARKER,
		LOCATION_MARKER,
		EXCEPTION_MARKER,
	];

	[Fact]
	public async Task DefaultLoggers_ShowAHeaderMarkerInTheState()
	{
		// The control: without it the tests below could pass because nothing is written at all
		using CapturingLoggerProvider logs = new();

		await SendAsync(logs, HttpStatusCode.OK, builder => builder).ConfigureAwait(true);

		Assert.Contains(logs.Entries, entry => entry.Contains(DEFAULT_HEADER_MARKER, StringComparison.Ordinal));
		Assert.Contains(logs.Entries, entry => entry.Contains(HANDLER_HEADER_MARKER, StringComparison.Ordinal));
		Assert.Contains(logs.Entries, entry => entry.Contains(SET_COOKIE_MARKER, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task UseCredentialSafeLogging_ForAnyStatus_WritesNoMarkerAndTheMethodAddressAndStatus(HttpStatusCode status)
	{
		using CapturingLoggerProvider logs = new();

		await SendAsync(logs, status, builder => builder.UseCredentialSafeLogging()).ConfigureAwait(true);

		AssertNoMarker(logs);
		CapturingLoggerProvider.LogRecord record = Assert.Single(logs.Records);
		Assert.Equal($"System.Net.Http.HttpClient.{CLIENT}.Request", record.Category);
		Assert.StartsWith($"HTTP GET https://{HOST}{PATH} returned {(int)status} after", record.Message, StringComparison.Ordinal);
		Assert.Contains(logs.Entries, entry => entry.EndsWith("Method=GET", StringComparison.Ordinal));
		Assert.Contains(logs.Entries, entry => entry.EndsWith($"Address=https://{HOST}{PATH}", StringComparison.Ordinal));
		Assert.Contains(logs.Entries, entry => entry.EndsWith($"StatusCode={(int)status}", StringComparison.Ordinal));
	}

	[Fact]
	public async Task UseCredentialSafeLogging_ForAThrowingSend_WritesNoMarkerAndTheExceptionTypeOnly()
	{
		using CapturingLoggerProvider logs = new();

		Exception? failure = await Record.ExceptionAsync(
			() => SendAsync(logs, null, builder => builder.UseCredentialSafeLogging())).ConfigureAwait(true);

		Assert.IsType<HttpRequestException>(failure);
		AssertNoMarker(logs);
		CapturingLoggerProvider.LogRecord record = Assert.Single(logs.Records);
		Assert.Equal(LogLevel.Warning, record.Level);
		Assert.StartsWith($"HTTP GET https://{HOST}{PATH} failed with System.Net.Http.HttpRequestException after", record.Message, StringComparison.Ordinal);
		Assert.Contains(logs.Entries, entry => entry.EndsWith("ExceptionType=System.Net.Http.HttpRequestException", StringComparison.Ordinal));
	}

	[Fact]
	public async Task UseCredentialSafeLogging_WithoutThePath_WritesSchemeAndHostOnly()
	{
		using CapturingLoggerProvider logs = new();

		await SendAsync(logs, HttpStatusCode.OK, builder => builder.UseCredentialSafeLogging(includePath: false)).ConfigureAwait(true);

		AssertNoMarker(logs);
		CapturingLoggerProvider.LogRecord record = Assert.Single(logs.Records);
		Assert.StartsWith($"HTTP GET https://{HOST} returned 200", record.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(PATH, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task UseCredentialSafeLogging_WhenAHostConfiguresDefaultLoggers_StillWritesNoMarker(bool defaultsFirst)
	{
		using CapturingLoggerProvider logs = new();

		await SendAsync(logs, HttpStatusCode.OK, builder => builder.UseCredentialSafeLogging(), services =>
		{
			// Run before or after the client is registered; either way the named removal wins
			if (defaultsFirst)
			{
				services.ConfigureHttpClientDefaults(defaults => defaults.AddDefaultLogger());
			}
		}, services =>
		{
			if (!defaultsFirst)
			{
				services.ConfigureHttpClientDefaults(defaults => defaults.AddDefaultLogger());
			}
		}).ConfigureAwait(true);

		AssertNoMarker(logs);
		Assert.Single(logs.Records);
	}

	[Fact]
	public async Task AddDefaultLogger_AfterTheExtension_RestoresTheDefaultRecords()
	{
		using CapturingLoggerProvider logs = new();

		await SendAsync(logs, HttpStatusCode.OK, builder => builder.UseCredentialSafeLogging().AddDefaultLogger()).ConfigureAwait(true);

		Assert.Contains(logs.Entries, entry => entry.Contains(DEFAULT_HEADER_MARKER, StringComparison.Ordinal));
		Assert.Contains(logs.Records, record => record.Category.EndsWith(".ClientHandler", StringComparison.Ordinal));
	}

	[Fact]
	public void UseCredentialSafeLogging_ForANullBuilder_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging(null!));
	}

	private static void AssertNoMarker(CapturingLoggerProvider logs)
	{
		foreach (string marker in _markers)
		{
			Assert.DoesNotContain(logs.Entries, entry => entry.Contains(marker, StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Sends one request carrying a marker in every position and returns once the response is read.
	/// </summary>
	/// <param name="logs">Receives the records of every category at <see cref="LogLevel.Trace"/>.</param>
	/// <param name="status">The status the primary handler answers with; <see langword="null"/> makes it throw.</param>
	/// <param name="configure">Applies the logging under test to the client.</param>
	/// <param name="beforeClient">Configures the services before the client is registered.</param>
	/// <param name="afterClient">Configures the services after the client is registered.</param>
	private static async Task SendAsync(
		CapturingLoggerProvider logs,
		HttpStatusCode? status,
		Func<IHttpClientBuilder, IHttpClientBuilder> configure,
		Action<IServiceCollection>? beforeClient = null,
		Action<IServiceCollection>? afterClient = null)
	{
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		beforeClient?.Invoke(services);

		IHttpClientBuilder builder = services
			.AddHttpClient(CLIENT, client => client.DefaultRequestHeaders.Add("X-Default-Marker", DEFAULT_HEADER_MARKER))
			.AddHttpMessageHandler(() => new AddHeaderHandler("X-Handler-Marker", HANDLER_HEADER_MARKER))
			.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(_ => status is null
				? throw new HttpRequestException($"The send failed: {EXCEPTION_MARKER}")
				: Task.FromResult(CreateResponse(status.Value))));
		configure(builder);
		afterClient?.Invoke(services);

		using ServiceProvider provider = services.BuildServiceProvider();
		HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(CLIENT);

		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"https://{USER_INFO_MARKER}:{PASSWORD_MARKER}@{HOST}{PATH}?token={QUERY_MARKER}"));
		request.Headers.Add("X-Request-Marker", REQUEST_HEADER_MARKER);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static HttpResponseMessage CreateResponse(HttpStatusCode status)
	{
		HttpResponseMessage response = new(status) { Content = new StringContent("{}") };
		response.Headers.TryAddWithoutValidation("Set-Cookie", $"session={SET_COOKIE_MARKER}");
		response.Headers.TryAddWithoutValidation("Location", $"https://other.example.test/{LOCATION_MARKER}");
		return response;
	}

	/// <summary>A handler that adds a header, as the OAuth2 handler adds its bearer token.</summary>
	private sealed class AddHeaderHandler(string name, string value) : DelegatingHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			request.Headers.Add(name, value);
			return base.SendAsync(request, cancellationToken);
		}
	}
}
