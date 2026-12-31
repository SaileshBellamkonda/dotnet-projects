// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>The operator actions: bulk terminate, suspend and resume, restart, and entity signal.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>The most instances one bulk control request may name.</summary>
	private const int MAX_BULK_INSTANCES = 100;

	private static void MapBulkControl(this RouteGroupBuilder group)
	{
		group.MapBulkOperation("/workflows/terminate", "TerminateWorkflows", "Requests termination of several workflow instances.",
			static (client, id, reason, ct) => client.TerminateAsync(id, reason, ct));
		group.MapBulkOperation("/workflows/suspend", "SuspendWorkflows", "Suspends several running workflow instances.",
			static (client, id, reason, ct) => client.SuspendAsync(id, reason, ct));
		group.MapBulkOperation("/workflows/resume", "ResumeWorkflows", "Resumes several suspended workflow instances.",
			static (client, id, reason, ct) => client.ResumeAsync(id, reason, ct));
	}

	/// <summary>Maps one control operation over a list of instances, reporting an outcome for each.</summary>
	/// <remarks><c>200</c> rather than <c>202</c>: the answer is the per-instance report, and only its accepted entries were queued.</remarks>
	private static void MapBulkOperation(
		this RouteGroupBuilder group,
		string pattern,
		string name,
		string summary,
		Func<IWorkflowClient, string, string, CancellationToken, Task> operation)
		=> group.MapPost(pattern, async Task<Results<Ok<BulkControlResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				BulkControlRequest request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveState(taskHub) is not { } store || context.ResolveClient(taskHub) is not { } client)
				{
					return TypedResults.NotFound();
				}

				if (request?.InstanceIds is not { Count: > 0 and <= MAX_BULK_INSTANCES } instanceIds)
				{
					return TypedResults.Problem($"InstanceIds must name from 1 to {MAX_BULK_INSTANCES} instances.", statusCode: StatusCodes.Status400BadRequest);
				}

				ILogger logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(WorkflowEndpoints));
				IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
				string reason = request.Reason ?? string.Empty;
				List<BulkControlResult> results = new(instanceIds.Count);

				foreach (string? instanceId in instanceIds)
				{
					BulkControlOutcome outcome;
					try
					{
						outcome = await ControlOneAsync(store, client, operation, instanceId, reason, patterns, cancellationToken).ConfigureAwait(false);
					}
					catch (WorkflowStoreException exception)
					{
						// One instance's failure is its own result: those already queued must still be reported.
						LogBulkControlFailed(logger, exception, name, instanceId);
						outcome = BulkControlOutcome.Failed;
					}

					results.Add(new BulkControlResult { InstanceId = instanceId ?? string.Empty, Outcome = outcome });
				}

				return TypedResults.Ok(new BulkControlResponse { Results = results });
			})
			.WithName(name)
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest])
			.WithSummary(summary)
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);

	/// <summary>Applies one control operation to one instance of a bulk request.</summary>
	/// <returns>A task completing with what was done.</returns>
	/// <remarks>
	/// The state is read first, so nothing is queued against an id nobody created: such a message would wait in the
	/// store for a later instance of the same id. For a restricted caller an instance whose names are not allowed is
	/// the same outcome as one nobody created, and it is decided before the instance's status is looked at, so the
	/// outcome never says that a hidden instance has finished. An entity id is rejected by its shape alone, whatever the
	/// name inside it.
	/// </remarks>
	private static async Task<BulkControlOutcome> ControlOneAsync(
		IWorkflowStateStore store,
		IWorkflowClient client,
		Func<IWorkflowClient, string, string, CancellationToken, Task> operation,
		string? instanceId,
		string reason,
		IReadOnlyList<string>? patterns,
		CancellationToken cancellationToken)
	{
		// An entity is not a workflow: terminating or suspending one would stop it applying operations.
		if (string.IsNullOrWhiteSpace(instanceId) || EntityInstanceId.IsEntity(instanceId))
		{
			return BulkControlOutcome.Rejected;
		}

		WorkflowSnapshot? snapshot = await store.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);
		if (snapshot is null || (patterns is not null && !WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId)))
		{
			return BulkControlOutcome.NotFound;
		}

		if (snapshot.Status.IsTerminal())
		{
			return BulkControlOutcome.Finished;
		}

		await operation(client, instanceId, reason, cancellationToken).ConfigureAwait(false);
		return BulkControlOutcome.Accepted;
	}

	/// <summary>Maps restart: a finished instance's name, version, input, tags and visibility, run again as a new instance.</summary>
	/// <remarks>
	/// Both policies are required, because it creates an instance on the strength of another one. The original is
	/// only read, never changed.
	/// </remarks>
	private static void MapWorkflowRestart(this RouteGroupBuilder group)
		=> group.MapPost("/workflows/{instanceId}/restart", static async Task<Results<Created<StartWorkflowResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				RestartWorkflowRequest? request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveState(taskHub) is not { } store || context.ResolveClient(taskHub) is not { } client)
				{
					return TypedResults.NotFound();
				}

				request ??= new RestartWorkflowRequest();
				if (!request.OverrideInput && request.Input is not null)
				{
					return TypedResults.Problem("Input is only used when OverrideInput is true.", statusCode: StatusCodes.Status400BadRequest);
				}

				string newInstanceId = string.IsNullOrWhiteSpace(request.NewInstanceId) ? Guid.NewGuid().ToString("N") : request.NewInstanceId;
				if (string.Equals(newInstanceId, instanceId, StringComparison.Ordinal) || EntityInstanceId.IsEntity(newInstanceId))
				{
					return TypedResults.Problem(
						"NewInstanceId must differ from the restarted instance's id and must not be an entity id ('@name@key').",
						statusCode: StatusCodes.Status400BadRequest);
				}

				if (RefuseInstanceId(nameof(request.NewInstanceId), newInstanceId) is { } refusal)
				{
					return refusal;
				}

				if (EntityInstanceId.IsEntity(instanceId))
				{
					return RestartConflict($"'{instanceId}' is a durable entity, not a workflow; it cannot be restarted.");
				}

				WorkflowSnapshot? source = await store.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);

				// Before any refusal that depends on what the instance is, so a hidden one answers as a missing one and
				// never as a conflict that proves it exists.
				if (source is null
					|| (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
						&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, source.Name, source.Instance.InstanceId)))
				{
					return TypedResults.NotFound();
				}

				if (!source.Status.IsTerminal())
				{
					return RestartConflict($"Instance '{instanceId}' has not finished. Terminate it first, or restart it once it finishes.");
				}

				// A restart may replace the input, which here chooses the entity and the operation.
				if (IsEntityCallName(source.Name))
				{
					return RestartConflict($"Instance '{instanceId}' made an entity call; call the entity again instead.");
				}

				if (IsEventRelayName(source.Name))
				{
					return RestartConflict($"Instance '{instanceId}' relayed an event; raise the event on the instance instead.");
				}

				if (IsConnectorTestName(source.Name))
				{
					return RestartConflict($"Instance '{instanceId}' tested a connector; run the test again instead.");
				}

				// The history holds what the instance was actually started with.
				ExecutionStartedRecord? started = await ReadExecutionStartedAsync(store, instanceId, source.Instance.ExecutionId, cancellationToken)
					.ConfigureAwait(false);

				if (source.Parent is not null || started?.Parent is not null)
				{
					return RestartConflict($"Instance '{instanceId}' is a sub-workflow; restart the workflow that created it.");
				}

				if (started is null && !request.OverrideInput)
				{
					return RestartConflict($"Instance '{instanceId}' has no recorded history to take its input from. Set OverrideInput and supply the input.");
				}

				// Wrapped so that the stored text, or the caller's bytes, reach the new instance unchanged.
				PreSerializedPayload input = new(request.OverrideInput ? PayloadPassthrough.ToStoredText(request.Input) : started?.Input);

				// Tags describe what the run is for, a hidden run stays hidden and the run counts against the same fairness key,
				// whoever restarts it. A deadline or a deferred start belonged to the original run's own moment, and no existing
				// instance is ever replaced.
				IReadOnlyDictionary<string, string>? tags = source.Tags is { Count: > 0 } ? source.Tags : null;
				StartWorkflowOptions? options = tags is not null || source.IsHidden || source.FairnessKey is not null
					? new StartWorkflowOptions { Tags = tags, IsHidden = source.IsHidden, FairnessKey = source.FairnessKey }
					: null;
				string? version = string.IsNullOrEmpty(source.Version) ? null : source.Version;

				WorkflowInstanceId created;
				try
				{
					created = await client.StartWorkflowAsync(newInstanceId, source.Name, version, input, options, cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowInstanceAlreadyExistsException)
				{
					return RestartConflict($"A workflow instance with id '{newInstanceId}' already exists.");
				}
				catch (ArgumentException exception)
				{
					return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
				}

				return TypedResults.Created(
					InstanceRouteFor(context, taskHub, created.InstanceId),
					new StartWorkflowResponse { InstanceId = created.InstanceId, ExecutionId = created.ExecutionId });
			})
			.WithName("RestartWorkflow")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
			.WithSummary("Starts a new instance with a finished instance's name, version, input, tags and visibility.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CREATE, WorkflowApiPolicies.WORKFLOWS_CONTROL);

	/// <summary>Reads the record of what an execution was started with.</summary>
	/// <returns>A task completing with the record, or <see langword="null"/> when the history holds none.</returns>
	private static async Task<ExecutionStartedRecord?> ReadExecutionStartedAsync(
		IWorkflowStateStore store,
		string instanceId,
		string? executionId,
		CancellationToken cancellationToken)
	{
		if (executionId is null)
		{
			return null;
		}

		IReadOnlyList<WorkflowHistoryEnvelope> events = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);

		// Found by its discriminator first, so an unreadable event elsewhere in the history does not matter here.
		WorkflowHistoryEnvelope? envelope = events.FirstOrDefault(static candidate =>
			string.Equals(Describe(candidate).EventType, nameof(WorkflowEventType.ExecutionStarted), StringComparison.OrdinalIgnoreCase));

		return envelope is null
			? null
			: (ExecutionStartedRecord?)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(ExecutionStartedRecord));
	}

	/// <summary>Maps signal: a fire-and-forget operation on a durable entity, which creates it if it does not exist.</summary>
	/// <remarks>
	/// The verb sits between the name and the key because the catch-all key must be last, as for force-release. Only the
	/// client is needed, not the entity facet: the message carries what the store needs to create the entity.
	/// </remarks>
	private static void MapEntitySignal(this RouteGroupBuilder group)
		=> group.MapPost("/entities/{entityName}/signal/{*entityKey}", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string entityName,
				string entityKey,
				SignalEntityRequest request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveClient(taskHub) is not { } client)
				{
					return TypedResults.NotFound();
				}

				if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
				{
					return refusal;
				}

				if (string.IsNullOrWhiteSpace(request?.Operation))
				{
					return TypedResults.Problem("An operation name is required.", statusCode: StatusCodes.Status400BadRequest);
				}

				// A restricted caller gets the plain 404 for an entity name outside its patterns; no message is sent.
				if (await IsEntityHiddenAsync(context, taskHub, name, entityKey, cancellationToken).ConfigureAwait(false))
				{
					return TypedResults.NotFound();
				}

				try
				{
					await client.SignalEntityAsync(
						EntityInstanceId.Format(name, entityKey),
						request.Operation,
						new PreSerializedPayload(PayloadPassthrough.ToStoredText(request.Input)),
						request.DeliverAt?.UtcDateTime,
						cancellationToken).ConfigureAwait(false);
				}
				catch (NotSupportedException exception)
				{
					// A host's own IWorkflowClient that never implemented the member.
					return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status501NotImplemented);
				}

				return TypedResults.Accepted(new Uri(EntityRouteFor(context, taskHub, name, entityKey), UriKind.Relative));
			})
			.WithName("SignalEntity")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Signals a durable entity, creating it if it does not exist.")
			.RequireAuthorization(WorkflowApiPolicies.ENTITIES_SIGNAL);

	private static ProblemHttpResult RestartConflict(string detail)
		=> TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict);

	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "{Operation} failed for instance '{InstanceId}'.")]
	private static partial void LogBulkControlFailed(ILogger logger, Exception exception, string operation, string? instanceId);
}
