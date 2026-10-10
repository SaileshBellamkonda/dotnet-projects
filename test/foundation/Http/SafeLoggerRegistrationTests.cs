// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Http;

namespace GoldBull.Http;

/// <summary>
/// The safe logger is applied once to each client name, so that a later registration on the same name leaves a logger the host
/// added in between.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SafeLoggerRegistrationTests
{
	private const string CLIENT = "shared";
	private const string MARKER = "marker-header-4711";

	[Fact]
	public async Task ASecondKeyOnTheSameClient_LeavesTheLoggerTheHostAddedBack()
	{
		ServiceCollection services = new();
		services.AddJsonHttpClient("a", CLIENT);
		services.AddHttpClient(CLIENT).AddDefaultLogger();
		services.AddJsonHttpClient("b", CLIENT);

		Assert.True(await WritesTheHeaderAsync(services).ConfigureAwait(true));
	}

	[Fact]
	public async Task AJsonClientOnTheNameOfAnOAuthClient_LeavesTheLoggerTheHostAddedBack()
	{
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT).AddOAuth2TokenHandler(configurationSectionName: "OAuth2", serviceKey: "api", validateOptionsOnStart: false);
		services.AddHttpClient(CLIENT).AddDefaultLogger();
		services.AddJsonHttpClient("a", CLIENT);

		// The token handler is not part of this test: it would ask an identity provider for a token.
		services.Configure<HttpClientFactoryOptions>(CLIENT, static options => options.HttpMessageHandlerBuilderActions.Clear());

		Assert.True(await WritesTheHeaderAsync(services).ConfigureAwait(true));
	}

	[Fact]
	public async Task ASecondKeyOnTheSameClient_WithoutAnOptOut_WritesNoHeader()
	{
		ServiceCollection services = new();
		services.AddJsonHttpClient("a", CLIENT);
		services.AddJsonHttpClient("b", CLIENT);

		Assert.False(await WritesTheHeaderAsync(services).ConfigureAwait(true));
	}

	private static async Task<bool> WritesTheHeaderAsync(ServiceCollection services)
	{
		using CapturingLoggerProvider logs = new();
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		using StubHttpMessageHandler handler = new(static _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
		services.AddHttpClient(CLIENT).ConfigurePrimaryHttpMessageHandler(() => handler);

		using ServiceProvider provider = services.BuildServiceProvider();
		using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(CLIENT);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("https://api.example.test/v1/items"));
		request.Headers.Add("X-Secret", MARKER);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotEmpty(logs.Entries);
		return logs.Entries.Any(static entry => entry.Contains(MARKER, StringComparison.Ordinal));
	}
}
