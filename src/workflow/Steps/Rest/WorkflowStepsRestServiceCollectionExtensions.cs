// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Steps.Rest.OpenApi.Internal;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>Registers what a host of the workflow API needs to publish and import REST connectors.</summary>
public static class WorkflowStepsRestServiceCollectionExtensions
{
	/// <summary>Registers the validator that checks a connector document before it is published.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add it to.</param>
	/// <returns>The services.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddRestConnectorPublishing(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton<IWorkflowConnectorValidator, RestConnectorValidator>();
		return services;
	}

	/// <summary>Registers the importer that drafts a connector document from an OpenAPI document.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add it to.</param>
	/// <returns>The services.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddOpenApiConnectorImport(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		services.TryAddSingleton<IWorkflowConnectorImporter, OpenApiConnectorDrafting>();
		return services;
	}
}
