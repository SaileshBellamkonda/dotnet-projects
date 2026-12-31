// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The API on a test server, signed in through <see cref="TestAuthenticationHandler"/>.
/// </summary>
internal sealed class ApiHost : IDisposable
{
	private readonly WebApplication _app;

	private ApiHost(WebApplication app) => _app = app;

	public IServiceProvider Services => _app.Services;

	public static async Task<ApiHost> StartAsync(
		OpsRotaPlusApiOptions? options = null,
		Action<WebApplicationBuilder>? configureBuilder = null,
		Action<WebApplication>? configureApp = null)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();
		// A store that knows no override; a test that registers its own wins, as the last registration does.
		builder.Services.AddSingleton(Fake<IOpsRotaPlusOverrideStore>.New().Instance);
		builder.Services.AddSingleton<IOpsRotaPlusHandOverNotifier>(new RecordingNotifier());
		builder.Services.AddSingleton(Fake<IOpsRotaPlusCalendarFeedStore>.New().Instance);
		configureBuilder?.Invoke(builder);
		builder.Services
			.AddAuthentication(TestAuthenticationHandler.SCHEME)
			.AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SCHEME, static _ => { });
		builder.Services.AddOpsRotaPlusApi(options);
		WebApplication app = builder.Build();
		app.MapOpsRotaPlusApi();
		configureApp?.Invoke(app);
		await app.StartAsync().ConfigureAwait(false);
		return new ApiHost(app);
	}

	/// <summary>Creates a client. With no user and no scopes the requests are anonymous.</summary>
	public HttpClient Client(string? user = null, string? scopes = null)
	{
		HttpClient client = _app.GetTestClient();

		if (user is not null)
		{
			client.DefaultRequestHeaders.TryAddWithoutValidation(TestAuthenticationHandler.USER_HEADER, user);
		}

		if (scopes is not null)
		{
			client.DefaultRequestHeaders.TryAddWithoutValidation(TestAuthenticationHandler.SCOPES_HEADER, scopes);
		}

		return client;
	}

	public IReadOnlyList<RouteEndpoint> Endpoints()
		=> [.. ((IEndpointRouteBuilder)_app).DataSources.SelectMany(static source => source.Endpoints).OfType<RouteEndpoint>()];

	/// <summary>Puts a value into every route parameter.</summary>
	public static string FillRoute(string pattern)
		=> System.Text.RegularExpressions.Regex.Replace(pattern, @"\{[^}]+\}", "11111111-2222-3333-4444-555555555555");

	public void Dispose() => ((IDisposable)_app).Dispose();
}
