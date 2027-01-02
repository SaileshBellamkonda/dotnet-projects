// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Builds the workflow REST API clients over an <see cref="HttpClient"/> the caller supplies.
/// </summary>
/// <remarks>
/// For a host that has to build the client itself, one per user scope for example, instead of registering it with
/// <see cref="WorkflowApiClientServiceCollectionExtensions.AddWorkflowApiClient"/>. The clients built here serialize
/// exactly as the registered ones do.
/// <para>
/// <strong>The base address may carry a path.</strong> Every route is appended below it, with or without a trailing
/// slash: over <c>https://ops.example.com/_api/workflow/</c> a client calls
/// <c>https://ops.example.com/_api/workflow/v1/api/...</c>, which is what reaching the API through a forwarder needs. The
/// <see cref="HttpClient"/> stays the caller's to configure and to dispose.
/// </para>
/// <para>
/// <strong>The request timeout is the caller's too.</strong> The factory builds no handler pipeline, so a client built here
/// waits as long as the <see cref="HttpClient"/> it is given does, 100 seconds unless set. To limit the wait as the
/// registered clients do, put a <see cref="WorkflowApiTimeoutHandler"/> in front of the primary handler of that client and
/// set its <see cref="HttpClient.Timeout"/> to <see cref="Timeout.InfiniteTimeSpan"/>; a host that uses the container
/// calls <see cref="WorkflowApiClientHttpClientBuilderExtensions.AddWorkflowApiRequestTimeout"/> on its named client. Without
/// the handler, the operations that run long on the server send the header <c>X-GoldBull-Request-Timeout: long</c>, which the
/// handler would have read and removed and which the API ignores.
/// </para>
/// </remarks>
public static class WorkflowApiClientFactory
{
	/// <summary>Builds a client of the control plane.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowApiClient Create(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds a client of the admin plane.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The admin API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowAdminApiClient CreateAdmin(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowAdminApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds a client of the approval routes.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The approval API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowApprovalApiClient CreateApprovals(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowApprovalApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds a client of the schedule routes.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The schedule API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowScheduleApiClient CreateSchedules(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowScheduleApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds a client of the limit and fairness routes.</summary>
	/// <param name="httpClient">The client that sends the requests. It needs a base address before the first call.</param>
	/// <returns>The limit API client.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowLimitApiClient CreateLimits(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowLimitApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Creates a client of the connector routes over an <see cref="HttpClient"/> the caller configured.</summary>
	/// <param name="httpClient">The client to send with, with its base address and credentials set.</param>
	/// <returns>The API client.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is <see langword="null"/>.</exception>
	public static IWorkflowConnectorApiClient CreateConnectors(HttpClient httpClient)
	{
		ArgumentNullException.ThrowIfNull(httpClient);

		return RestService.ForGenerated<IWorkflowConnectorApiClient>(httpClient, CreateSettings());
	}

	/// <summary>Builds the settings every workflow API client uses.</summary>
	/// <returns>New settings.</returns>
	/// <remarks>
	/// The serializer mirrors the API's own settings: camelCase, nulls omitted, enums as strings. These are not defaults
	/// — a mismatch here deserializes silently into empty objects rather than failing. The URL resolution is named
	/// although it is Refit's default, because it is what keeps the base address's path in front of every route; the
	/// other mode would replace that path.
	/// </remarks>
	internal static RefitSettings CreateSettings() => new()
	{
		ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
		{
			// Refit builds no type metadata by itself
			TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
			PropertyNameCaseInsensitive = true,
			Converters = { new JsonStringEnumConverter() },
		}),
		UrlResolution = UrlResolutionMode.RefitLegacy,
	};
}
