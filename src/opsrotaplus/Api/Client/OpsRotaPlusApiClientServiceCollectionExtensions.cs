// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Registers the client of the OpsRotaPlus API.
/// </summary>
public static class OpsRotaPlusApiClientServiceCollectionExtensions
{
	/// <summary>Adds <see cref="IOpsRotaPlusApiClient"/> over the HTTP client factory.</summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="baseAddress">The address of the server, without the <c>/opsrotaplus/v1</c> part.</param>
	/// <param name="configureClient">Changes to the HTTP client, or <see langword="null"/>.</param>
	/// <returns>The builder of the HTTP client, to add the handler that sends the credential.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="baseAddress"/> is <see langword="null"/>.</exception>
	public static IHttpClientBuilder AddOpsRotaPlusApiClient(
		this IServiceCollection services,
		Uri baseAddress,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(baseAddress);

		return services
			.AddRefitGeneratedClient<IOpsRotaPlusApiClient>(OpsRotaPlusApiClientFactory.CreateSettings())
			.RemoveAllLoggers()
			.ConfigureHttpClient(client =>
			{
				client.BaseAddress = baseAddress;
				configureClient?.Invoke(client);
			});
	}
}
