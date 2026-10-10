// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using Microsoft.Extensions.Configuration;

namespace GoldBull.Http;

/// <summary>
/// Builds a service provider with a token endpoint stub, an API stub and an HTTP client whose pipeline carries the OAuth2 handler.
/// </summary>
internal sealed class OAuth2Harness : IDisposable
{
	private readonly ServiceProvider _provider;
	private int _tokensIssued;

	/// <summary>Initializes a new instance of the <see cref="OAuth2Harness"/> class.</summary>
	/// <param name="settings">Extra configuration keys below the <c>OAuth2</c> section (for example <c>GrantType</c>).</param>
	/// <param name="tokenJson">Builds the token endpoint's JSON from the 1-based number of the token being issued.</param>
	/// <param name="api">Answers a request to the protected API.</param>
	/// <param name="tokenContent">Wraps the token JSON into the response content; defaults to <see cref="StringContent"/>.</param>
	/// <param name="tokenStatus">The status the token endpoint answers with; the JSON is the body whatever the status.</param>
	/// <param name="logs">Receives the records of every category at <see cref="LogLevel.Trace"/>; none when <see langword="null"/>.</param>
	/// <param name="configureServices">Runs after the registrations, so a test can act as the host that changes them.</param>
	public OAuth2Harness(
		IDictionary<string, string?>? settings = null,
		Func<int, string>? tokenJson = null,
		Func<RecordedRequest, Task<HttpResponseMessage>>? api = null,
		Func<string, HttpContent>? tokenContent = null,
		HttpStatusCode tokenStatus = HttpStatusCode.OK,
		ILoggerProvider? logs = null,
		Action<IServiceCollection>? configureServices = null)
	{
		Dictionary<string, string?> configuration = new(StringComparer.Ordinal)
		{
			["OAuth2:ClientId"] = "client",
			["OAuth2:ClientSecret"] = "secret",
			["OAuth2:TokenEndpoint"] = "https://auth.example/token",
			["OAuth2:HttpClientName"] = "token",
		};

		foreach (KeyValuePair<string, string?> setting in settings ?? new Dictionary<string, string?>())
		{
			configuration["OAuth2:" + setting.Key] = setting.Value;
		}

		Func<int, string> json = tokenJson ?? (n => $$"""{"access_token":"t{{n}}","token_type":"Bearer","expires_in":3600}""");
		Func<string, HttpContent> content = tokenContent ?? (text => new StringContent(text, Encoding.UTF8, "application/json"));

		TokenEndpoint = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(tokenStatus)
		{
			Content = content(json(Interlocked.Increment(ref _tokensIssued))),
		}));
		ProtectedApi = new StubHttpMessageHandler(api ?? (_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));

		ServiceCollection services = new();
		if (logs is not null)
		{
			_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		}

		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());

		// A blank name means the dedicated client the registration adds; a host that names its own client applies the safe logging itself
		string? tokenClientName = configuration["OAuth2:HttpClientName"];
		IHttpClientBuilder tokenClient = services.AddHttpClient(string.IsNullOrWhiteSpace(tokenClientName) ? OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME : tokenClientName)
			.ConfigurePrimaryHttpMessageHandler(() => TokenEndpoint);
		if (!string.IsNullOrWhiteSpace(tokenClientName))
		{
			_ = tokenClient.UseCredentialSafeLogging();
		}

		_ = services.AddHttpClient("api", client => client.BaseAddress = new Uri("https://api.example/"))
			.ConfigurePrimaryHttpMessageHandler(() => ProtectedApi)
			.AddOAuth2TokenHandler("OAuth2");
		configureServices?.Invoke(services);

		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the stub that answers token requests.</summary>
	public StubHttpMessageHandler TokenEndpoint { get; }

	/// <summary>Gets the stub that answers requests to the protected API.</summary>
	public StubHttpMessageHandler ProtectedApi { get; }

	/// <summary>Gets the options instance the handler was built from.</summary>
	public OAuth2ClientOptions Options => _provider.GetRequiredService<IOptions<OAuth2ClientOptions>>().Value;

	/// <summary>Creates an HTTP client for the protected API; the pipeline holds the OAuth2 handler.</summary>
	/// <returns>The client.</returns>
	public HttpClient CreateApiClient() => _provider.GetRequiredService<IHttpClientFactory>().CreateClient("api");

	/// <inheritdoc />
	public void Dispose() => _provider.Dispose();
}
