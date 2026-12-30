// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowConnectorEndpoints
{
	// The order of the checks matters: nothing about the hub's connectors or workers is told to a caller before the
	// names of the document have been judged against the caller's patterns.
	private static async Task<Results<Created<ConnectorResponse>, ProblemHttpResult>> PublishAsync(
		HttpContext context, string taskHub, string name, CancellationToken cancellationToken)
	{
		ConnectorAuditEntry audit = ConnectorAudit.Of(context);
		if (Store(context, taskHub) is not { } store)
		{
			return HubMissing(context);
		}

		if (store is not IWorkflowConnectorPublishingStore connectors)
		{
			return FacetMissing(context);
		}

		if (await ReadBodyAsync(context, WorkflowConnectorLimits.MAX_DOCUMENT_BYTES, cancellationToken).ConfigureAwait(false) is not { } body)
		{
			return TooLarge(context, WorkflowConnectorLimits.MAX_DOCUMENT_BYTES);
		}

		if (Decode(body) is not { } document)
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The document is not UTF-8 text.");
		}

		audit.Sha256 = WorkflowConnectorVersion.ComputeSha256(document);
		if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
		{
			return ValidatorMissing(context);
		}

		WorkflowConnectorValidation validation = validator.Validate(document);
		if (validation.Problems.Count > 0)
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The connector document is refused.", validation.Problems);
		}

		audit.Version = validation.Version.ToString(CultureInfo.InvariantCulture);
		if (!string.Equals(validation.Name, name, StringComparison.Ordinal))
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The name in the document differs from the name in the route.");
		}

		ConnectorWorkers workers = await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			&& !workers.Allows(patterns, validation.StepNames))
		{
			return Refuse(context, StatusCodes.Status403Forbidden, NAMES_REFUSED);
		}

		if (RefuseWorkers(context, workers) is { } refusal)
		{
			return refusal;
		}

		if (NameProblems(workers, validation) is { Count: > 0 } problems)
		{
			return Refuse(context, StatusCodes.Status400BadRequest, "The connector document is refused.", problems);
		}

		(int otherSteps, int otherBytes) = workers.OtherSteps();
		WorkflowConnectorPublication publication = new()
		{
			Name = name,
			Version = validation.Version,
			Document = document,
			StepCount = validation.StepCount,
			SchemaBytes = validation.SchemaBytes,
			MaxActiveSteps = Math.Max(0, WorkflowWorkerRegistryLimits.MAX_STEPS - otherSteps),
			MaxActiveSchemaBytes = Math.Max(0, WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES - otherBytes),
		};

		try
		{
			WorkflowConnectorVersion published = await connectors
				.PublishConnectorAsync(publication, ConnectorAudit.Actor(context), cancellationToken)
				.ConfigureAwait(false);
			return TypedResults.Created(
				new Uri(
					WorkflowEndpoints.RouteFor(context, taskHub, string.Create(CultureInfo.InvariantCulture, $"connectors/{name}/versions/{published.Version}")),
					UriKind.Relative),
				ConnectorResponse.From(published));
		}
		catch (WorkflowConnectorAlreadyExistsException)
		{
			return Refuse(context, StatusCodes.Status409Conflict, "The task hub already holds this version of the connector. Publish a higher version.");
		}
		catch (WorkflowConnectorLimitExceededException)
		{
			return Refuse(context, StatusCodes.Status409Conflict, "The task hub would pass its limit of connector versions, published steps or step schema bytes.");
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, exception.Message);
		}
	}

	private static ProblemHttpResult? RefuseWorkers(HttpContext context, ConnectorWorkers workers)
	{
		if (!workers.HasRegistry)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, "The configured store for this task hub keeps no worker registry.");
		}

		if (!workers.AllCapable)
		{
			return Refuse(context, StatusCodes.Status409Conflict, "A live worker of the task hub cannot run published connectors. Upgrade or stop it first.");
		}

		return workers.KeyCount > 1
			? Refuse(context, StatusCodes.Status409Conflict, "The live workers of the task hub run published connectors under different service keys.")
			: null;
	}

	private static Task<Results<Ok<ConnectorResponse>, ProblemHttpResult>> RetireAsync(
		HttpContext context, string taskHub, string name, int version, CancellationToken cancellationToken)
		=> SetStatusAsync(context, taskHub, name, version, WorkflowConnectorStatus.Retired, cancellationToken);

	private static Task<Results<Ok<ConnectorResponse>, ProblemHttpResult>> BlockAsync(
		HttpContext context, string taskHub, string name, int version, CancellationToken cancellationToken)
		=> SetStatusAsync(context, taskHub, name, version, WorkflowConnectorStatus.Blocked, cancellationToken);

	private static async Task<Results<Ok<ConnectorResponse>, ProblemHttpResult>> SetStatusAsync(
		HttpContext context, string taskHub, string name, int version, WorkflowConnectorStatus status, CancellationToken cancellationToken)
	{
		ConnectorAuditEntry audit = ConnectorAudit.Of(context);
		if (Store(context, taskHub) is not { } store)
		{
			return HubMissing(context);
		}

		if (store is not IWorkflowConnectorPublishingStore connectors)
		{
			return FacetMissing(context);
		}

		IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
		ConnectorWorkers? workers = patterns is null ? null : await ConnectorWorkers.ReadAsync(store, cancellationToken).ConfigureAwait(false);
		if (!WorkflowConnectorLimits.IsValidName(name) || version < 1 || workers is { KeyKnown: false })
		{
			return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
		}

		try
		{
			if (await connectors.GetConnectorAsync(name, version, cancellationToken: cancellationToken).ConfigureAwait(false) is not { } row)
			{
				return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
			}

			audit.Sha256 = row.Sha256;
			if (patterns is not null)
			{
				if (context.RequestServices.GetService<IWorkflowConnectorValidator>() is not { } validator)
				{
					return ValidatorMissing(context);
				}

				if (await context.RequestServices.GetRequiredService<ConnectorStepNames>().GetAsync(connectors, validator, row, cancellationToken).ConfigureAwait(false) is not { } steps
					|| !workers!.Allows(patterns, steps))
				{
					return Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
				}
			}

			return await connectors.SetConnectorStatusAsync(name, version, status, ConnectorAudit.Actor(context), cancellationToken).ConfigureAwait(false) is { } changed
				? TypedResults.Ok(ConnectorResponse.From(changed))
				: Refuse(context, StatusCodes.Status404NotFound, NOT_FOUND);
		}
		catch (WorkflowConnectorStatusConflictException)
		{
			return Refuse(context, StatusCodes.Status409Conflict, "The status of a version only moves from active to retired or blocked, and from retired to blocked.");
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return Refuse(context, StatusCodes.Status501NotImplemented, exception.Message);
		}
	}
}
