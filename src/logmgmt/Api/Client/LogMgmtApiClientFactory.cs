// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>Builds the client of the log API over an <see cref="HttpClient"/> the caller supplies.</summary>
/// <remarks>For a host that builds the client itself, one for each user for example, instead of registering it.</remarks>
public static class LogMgmtApiClientFactory
{
	/// <summary>Builds a client that serializes as the registered one does.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static ILogSearchApiClient Create(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<ILogSearchApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds a client of the hold and partition routes that serializes as the registered one does.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static ILogHoldApiClient CreateHoldClient(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<ILogHoldApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Creates a client of the export route over an <see cref="HttpClient"/>.</summary>
	/// <param name="httpClient">The client, with the base address of the API.</param>
	/// <returns>The client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static ILogExportApiClient CreateExportClient(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<ILogExportApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds the settings of every client of the log API.</summary>
	/// <returns>New settings.</returns>
	internal static RefitSettings CreateSettings() => new()
	{
		ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions(LogSearchApiJsonContext.Default.Options)),
		UrlResolution = UrlResolutionMode.RefitLegacy,
	};
}
