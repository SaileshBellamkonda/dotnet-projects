// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Gives a test the JSON client that the registration of the Slack service makes, on an <see cref="HttpClient"/> of the test.
/// </summary>
internal static class SlackJsonClient
{
	public static IJsonHttpClient On(HttpClient httpClient)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IHttpClientFactory>(new SingleClientFactory(httpClient));
		_ = services.AddJsonHttpClient("slack");
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredKeyedService<IJsonHttpClient>("slack");
	}

	private sealed class SingleClientFactory(HttpClient httpClient) : IHttpClientFactory
	{
		public HttpClient CreateClient(string name) => httpClient;
	}
}
