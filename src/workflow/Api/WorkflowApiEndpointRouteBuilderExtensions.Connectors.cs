// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <content>The connector routes.</content>
public static partial class WorkflowApiEndpointRouteBuilderExtensions
{
	/// <summary>Maps the routes that list, view, validate, import, publish, retire, block and test connectors.</summary>
	/// <param name="app">The host to map onto, after <see cref="MapWorkflowApi"/>.</param>
	/// <returns><paramref name="app"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="app"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Call it only when <see cref="WorkflowApiOptions.EnableConnectors"/> is set. The routes that change anything answer only
	/// while <see cref="WorkflowApiOptions.EnableConnectorPublishing"/> is set too. Validating and publishing need an
	/// <see cref="IWorkflowConnectorValidator"/> and importing needs an <see cref="IWorkflowConnectorImporter"/>, which the host
	/// registers. Discovery reports the <c>connectors</c> feature once this has run, for a hub whose store keeps connectors.
	/// </remarks>
	public static WebApplication MapWorkflowConnectorApi(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		WorkflowApiOptions apiOptions = app.Services.GetRequiredService<WorkflowApiOptions>();

		RouteGroupBuilder connectors = app
			.MapGroup($"{apiOptions.RoutePrefix.TrimEnd('/')}/{{taskHub}}")
			.WithTags("WorkflowConnectors")
			.WithMetadata(RawRouteValuesMarker.Instance)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden)
			.WithNameGate();

		connectors.AllowConfiguredOrigins(apiOptions);
		connectors.AnswerDeletedHubAsNotFound();
		connectors.MapWorkflowConnectorEndpoints();
		app.Services.GetRequiredService<WorkflowApiPlanes>().ConnectorsMapped = true;

		return app;
	}
}
