// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowConnectorEndpoints
{
	private static async Task<Results<Ok<IReadOnlyList<ConnectorResponse>>, ProblemHttpResult>> ListAsync(
		HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		if (Store(context, taskHub) is not { } store)
		{
			return HubMissing(context);
		}

		if (store is not IWorkflowConnectorStore connectors)
		{
			return FacetMissing(context);
		}

		try
		{
			IEnumerable<WorkflowConnectorVersion> rows = await connectors.ListConnectorsAsync(cancellationToken).ConfigureAwait(false);
			if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns)
			{
				if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
				{
					return ValidatorMissing(context);
				}

				ConnectorWorkers workers = await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
				ConnectorStepNames names = context.RequestServices.GetRequiredService<ConnectorStepNames>();
				List<WorkflowConnectorVersion> allowed = [];
				foreach (WorkflowConnectorVersion row in workers.KeyKnown ? rows : [])
				{
					if (await names.GetAsync(connectors, validator, row, cancellationToken).ConfigureAwait(false) is { } steps
						&& workers.Allows(patterns, steps))
					{
						allowed.Add(row);
					}
				}

				rows = allowed;
			}

			return TypedResults.Ok<IReadOnlyList<ConnectorResponse>>(
				[.. rows.OrderBy(static row => row.Name, StringComparer.Ordinal).ThenBy(static row => row.Version).Select(ConnectorResponse.From)]);
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, exception.Message);
		}
	}

	private static async Task<Results<Ok<ConnectorDetailResponse>, ProblemHttpResult>> ViewAsync(
		HttpContext context, string taskHub, string name, int version, CancellationToken cancellationToken)
	{
		if (Store(context, taskHub) is not { } store)
		{
			return HubMissing(context);
		}

		if (store is not IWorkflowConnectorStore connectors)
		{
			return FacetMissing(context);
		}

		if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
		{
			return ValidatorMissing(context);
		}

		IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
		ConnectorWorkers workers = await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
		if (!WorkflowConnectorLimits.IsValidName(name) || version < 1 || (patterns is not null && !workers.KeyKnown))
		{
			return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
		}

		try
		{
			if (await connectors.GetConnectorAsync(name, version, cancellationToken: cancellationToken).ConfigureAwait(false) is not { Document: { } document } row)
			{
				return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
			}

			IReadOnlyList<string> steps = await context.RequestServices.GetRequiredService<ConnectorStepNames>()
				.GetAsync(connectors, validator, row, cancellationToken).ConfigureAwait(false) ?? [];

			// A hidden connector answers as a missing one.
			if (patterns is not null && !workers.Allows(patterns, steps))
			{
				return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
			}

			return TypedResults.Ok(new ConnectorDetailResponse
			{
				Connector = ConnectorResponse.From(row),
				Document = document,
				StepNames = [.. steps.Select(workers.Keyed)],
				StepNamesKeyed = workers.KeyKnown,
			});
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, exception.Message);
		}
	}

	private static async Task<Results<Ok<ConnectorValidationResponse>, ProblemHttpResult>> ValidateAsync(
		HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		if (Store(context, taskHub) is not { } store)
		{
			return HubMissing(context);
		}

		if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
		{
			return ValidatorMissing(context);
		}

		if (await ReadBodyAsync(context, WorkflowConnectorLimits.MAX_DOCUMENT_BYTES, cancellationToken).ConfigureAwait(false) is not { } body)
		{
			return TooLarge(context, WorkflowConnectorLimits.MAX_DOCUMENT_BYTES);
		}

		if (Decode(body) is not { } document)
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The document is not UTF-8 text.");
		}

		WorkflowConnectorValidation validation = validator.Validate(document);
		if (validation.Problems.Count > 0)
		{
			return TypedResults.Ok(new ConnectorValidationResponse { Problems = validation.Problems });
		}

		ConnectorWorkers workers = await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			&& !workers.Allows(patterns, validation.StepNames))
		{
			return Refuse(context, StatusCodes.Status403Forbidden, NAMES_REFUSED);
		}

		IReadOnlyList<string> problems = NameProblems(workers, validation);
		return TypedResults.Ok(problems.Count > 0
			? new ConnectorValidationResponse { Problems = problems }
			: new ConnectorValidationResponse
			{
				Problems = [],
				Name = validation.Name,
				Version = validation.Version,
				StepNames = [.. validation.StepNames.Select(workers.Keyed)],
				StepNamesKeyed = workers.KeyKnown,
				StepCount = validation.StepCount,
				SchemaBytes = validation.SchemaBytes,
			});
	}

	// The validator measures the names without a service key, which the step catalogue counts too.
	private static IReadOnlyList<string> NameProblems(ConnectorWorkers workers, WorkflowConnectorValidation validation)
		=> validation.StepNames.Any(name => workers.Keyed(name).Length > WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH)
			? [$"A step name with the service key of the hub is longer than {WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH} characters."]
			: [];

	private static async Task<Results<Ok<ConnectorImportResponse>, ProblemHttpResult>> ImportAsync(
		HttpContext context,
		string taskHub,
		string? name,
		int? version,
		[FromQuery(Name = "operation")] string[]? operations,
		CancellationToken cancellationToken)
	{
		if (Store(context, taskHub) is null)
		{
			return HubMissing(context);
		}

		if (context.RequestServices.GetService<IWorkflowConnectorImporter>() is not { } importer)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, "The host registers no connector importer.");
		}

		if (string.IsNullOrWhiteSpace(name))
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The name of the connector to draft is required.");
		}

		if (await ReadBodyAsync(context, WorkflowConnectorLimits.MAX_IMPORT_BYTES, cancellationToken).ConfigureAwait(false) is not { } body)
		{
			return TooLarge(context, WorkflowConnectorLimits.MAX_IMPORT_BYTES);
		}

		MemoryStream description = new(body, writable: false);
		await using ConfiguredAsyncDisposable descriptionRelease = description.ConfigureAwait(false);
		WorkflowConnectorImport imported = importer.Import(
			description, new WorkflowConnectorImportOptions { Name = name, Version = version ?? 1, Operations = operations ?? [] });
		return TypedResults.Ok(new ConnectorImportResponse
		{
			Document = imported.Document,
			Errors = imported.Errors,
			Warnings = imported.Warnings,
			AuthenticationHints = imported.AuthenticationHints,
		});
	}
}
