// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>Registers the client of the log API.</summary>
public static class LogMgmtApiClientServiceCollectionExtensions
{
	/// <summary>Adds an <see cref="ILogSearchApiClient"/> bound to a base address.</summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The address of the API; a path on it is kept in front of every route.</param>
	/// <param name="configureClient">An optional hook to configure the underlying <see cref="HttpClient"/>.</param>
	/// <returns>The Refit builder, so a caller can add handlers, typically the one that attaches a credential.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// No authentication is attached: how a token is obtained differs from caller to caller. The default loggers of
	/// <see cref="IHttpClientFactory"/> write header values, a bearer token among them, so they are removed.
	/// </remarks>
	public static IHttpClientBuilder AddLogMgmtApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		RefitSettings settings = new()
		{
			ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions(LogSearchApiJsonContext.Default.Options)),
			UrlResolution = UrlResolutionMode.RefitLegacy,
		};

		return services.AddRefitGeneratedClient<ILogSearchApiClient>(settings)
			.RemoveAllLoggers()
			.ConfigureHttpClient(client =>
			{
				client.BaseAddress = baseAddress;
				configureClient?.Invoke(client);
			});
	}
}
