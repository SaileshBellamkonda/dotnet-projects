// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Creates the client of the OpsRotaPlus API over an <see cref="HttpClient"/> the caller owns.
/// </summary>
public static class OpsRotaPlusApiClientFactory
{
	/// <summary>Creates a client.</summary>
	/// <param name="httpClient">The HTTP client, with the address of the API as its base address.</param>
	/// <returns>The client.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IOpsRotaPlusApiClient Create(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IOpsRotaPlusApiClient>(httpClient, CreateSettings());
	}

	internal static RefitSettings CreateSettings() => new()
	{
		ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions(OpsRotaPlusApiJsonContext.Default.Options)),
		UrlResolution = UrlResolutionMode.RefitLegacy,
	};
}
