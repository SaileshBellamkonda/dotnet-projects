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

internal static partial class WorkflowEndpoints
{
	/// <summary>The answer for a caller-chosen instance id that is already in use, whoever holds it.</summary>
	/// <param name="instanceId">The id the caller asked for, which the answer repeats.</param>
	/// <returns>The <c>409</c> problem, which says nothing of the instance that holds the id.</returns>
	private static ProblemHttpResult InstanceIdTaken(string? instanceId)
		=> TypedResults.Problem(
			$"A workflow instance with id '{instanceId}' already exists.",
			statusCode: StatusCodes.Status409Conflict);

	private static void MapWorkflowControl(this RouteGroupBuilder group)
	{
		group.MapPost("/workflows", static async Task<Results<Created<StartWorkflowResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StartWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(request?.Name))
			{
				return TypedResults.Problem("A workflow name is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (IsEntityCallName(request.Name))
			{
				return TypedResults.Problem(
					$"'{request.Name}' is reserved for entity calls; call the entity instead.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			if (IsEventRelayName(request.Name))
			{
				return TypedResults.Problem(
					$"'{request.Name}' is reserved for the event relay; raise the event on the instance instead.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			if (IsConnectorTestName(request.Name))
			{
				return TypedResults.Problem(
					$"'{request.Name}' is reserved for connector tests; test the connector instead.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			// Before anything else is read or created: a name outside the caller's patterns cannot be started, and the
			// reserved names were refused above.
			IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (patterns is not null && !WorkflowNamePatterns.IsAllowed(patterns, request.Name))
			{
				return TypedResults.Problem("The caller may not start workflows of this name.", statusCode: StatusCodes.Status403Forbidden);
			}

			// An explicit id of the shape an entity has addresses that entity, so the entity name is judged too: otherwise a start
			// of an allowed name could occupy the address of a hidden entity, or learn from a taken id that it exists. The answer is
			// the one a disallowed name gets, before anything is read or created.
			if (patterns is not null
				&& !string.IsNullOrWhiteSpace(request.InstanceId)
				&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, request.Name, request.InstanceId))
			{
				return TypedResults.Problem("The caller may not start workflows of this name.", statusCode: StatusCodes.Status403Forbidden);
			}

			if (request.ReuseIfStatus is not null && string.IsNullOrWhiteSpace(request.InstanceId))
			{
				return TypedResults.Problem("ReuseIfStatus requires an explicit InstanceId.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!string.IsNullOrWhiteSpace(request.InstanceId) && RefuseInstanceId(nameof(request.InstanceId), request.InstanceId) is { } refusal)
			{
				return refusal;
			}

			// Wrapped, not handed over as a bare string. The client serializes whatever object it is given, so a
			// string of JSON would be re-encoded into a JSON string literal and the workflow would receive quoted,
			// escaped text instead of its input.
			PreSerializedPayload input = new(PayloadPassthrough.ToStoredText(request.Input));

			// Generated here rather than through the client's own generate-id overload, so every path, with or
			// without tags/a deferred start/reuse/hiding, goes through the one overload that accepts StartWorkflowOptions.
			string instanceId = string.IsNullOrWhiteSpace(request.InstanceId) ? Guid.NewGuid().ToString("N") : request.InstanceId;

			// ReuseIfStatus is the one way a start replaces what is there, history and all, with a run of the requested name.
			// For a restricted caller it may only replace an instance the caller may see, so a hidden one counts as taken and
			// is left alone. Without it the store replaces nothing, and a taken id answers as taken whoever holds it. The
			// read and the create are two steps: see the report for what remains between them.
			if (patterns is not null && request.ReuseIfStatus is not null)
			{
				// A store that cannot say what the id holds cannot be asked to replace it for a restricted caller.
				if (context.ResolveState(taskHub) is not { } existing)
				{
					return NameFilteringUnavailable();
				}

				if (await existing.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is { } current
					&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, current.Name, current.Instance.InstanceId))
				{
					return InstanceIdTaken(request.InstanceId);
				}
			}
			string? fairnessKey = await context.ResolveFairnessKeyAsync(taskHub, request.FairnessKey, cancellationToken).ConfigureAwait(false);
			StartWorkflowOptions? options = request.Tags is not null || request.StartAt is not null || request.ReuseIfStatus is not null || request.IsHidden || fairnessKey is not null
				? new StartWorkflowOptions { Tags = request.Tags, StartAt = request.StartAt, ReuseIfStatus = request.ReuseIfStatus, IsHidden = request.IsHidden, FairnessKey = fairnessKey }
				: null;

			WorkflowInstanceId started;
			try
			{
				started = await client.StartWorkflowAsync(instanceId, request.Name, request.Version, input, options, cancellationToken).ConfigureAwait(false);
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				// A caller-chosen id that is already taken is the caller's problem to see, not a 500. Retrying a
				// create is an ordinary client behaviour, so this has to read as a conflict rather than an outage.
				return InstanceIdTaken(request.InstanceId);
			}
			catch (ArgumentException exception)
			{
				// StartWorkflowOptions validation (tag shape, a non-terminal ReuseIfStatus) throws ArgumentException
				// from the client, before anything reached the store.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}

			return TypedResults.Created(
				InstanceRouteFor(context, taskHub, started.InstanceId),
				new StartWorkflowResponse { InstanceId = started.InstanceId, ExecutionId = started.ExecutionId });
		})
		.WithName("StartWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Starts a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CREATE);

		group.MapPost("/workflows/{instanceId}/terminate", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
			{
				return TypedResults.NotFound();
			}

			if (await RefuseControlAsync(context, taskHub, instanceId, cancellationToken).ConfigureAwait(false) is { } refused)
			{
				return refused;
			}

			await client.TerminateAsync(instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);

			// Accepted, not Ok: termination is a queued message, not a synchronous state change. Reporting 200
			// would tell a caller the instance has stopped when it may still be mid-turn.
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("TerminateWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Requests termination of a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);

		group.MapPost("/workflows/{instanceId}/rewind", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
			{
				return TypedResults.NotFound();
			}

			if (await RefuseControlAsync(context, taskHub, instanceId, cancellationToken).ConfigureAwait(false) is { } refused)
			{
				return refused;
			}

			if (await RefuseConnectorTestAsync(context, taskHub, instanceId, cancellationToken).ConfigureAwait(false) is { } test)
			{
				return test;
			}

			await client.RewindAsync(instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("RewindWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Rewinds a failed workflow instance so it can be retried.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);

		group.MapControl("/workflows/{instanceId}/suspend", "SuspendWorkflow", "Suspends a running workflow instance.",
			WorkflowApiPolicies.WORKFLOWS_CONTROL, static (client, id, reason, ct) => client.SuspendAsync(id, reason, ct));
		group.MapControl("/workflows/{instanceId}/resume", "ResumeWorkflow", "Resumes a suspended workflow instance.",
			WorkflowApiPolicies.WORKFLOWS_CONTROL, static (client, id, reason, ct) => client.ResumeAsync(id, reason, ct));

		group.MapPost("/workflows/{instanceId}/raiseEvent/{eventName}", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string eventName,
			JsonElement? input,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (RefuseInstanceId(nameof(instanceId), instanceId) is { } refusal)
			{
				return refusal;
			}

			// An event raised at an entity is a signal: the client sends it with the instance row that creates the entity,
			// and it chooses the entity and the operation. That is what the signal policy guards, so this route, which
			// has only the raise-event policy, refuses it before anything is sent. The parse is the client's own, so an
			// id the client would treat as an entity is refused here whatever its name.
			if (EntityInstanceId.TryParse(instanceId, out _, out _))
			{
				return TypedResults.Problem(
					$"'{instanceId}' is a durable entity, not a workflow: an event raised at it would create it and choose its operation without the signal policy. "
					+ $"Signal it instead: POST /entities/{{entityName}}/signal/{{entityKey}}, policy {WorkflowApiPolicies.ENTITIES_SIGNAL}.",
					statusCode: StatusCodes.Status409Conflict);
			}

			// After the entity refusal, which depends on the shape of the id and not on what is stored: it says nothing of a
			// hidden entity that any other entity-shaped id would not.
			if (await RefuseControlAsync(context, taskHub, instanceId, cancellationToken).ConfigureAwait(false) is { } refused)
			{
				return refused;
			}

			// The payload goes through as text, not as a deserialized object: the client serializes whatever it is
			// given, so handing it a JsonElement would re-encode the caller's bytes on the way past.
			await client.RaiseEventAsync(instanceId, eventName, new PreSerializedPayload(PayloadPassthrough.ToStoredText(input)), cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("RaiseWorkflowEvent")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Raises an external event into a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_RAISE_EVENT);

		group.MapDelete("/workflows/{instanceId}", static async Task<Results<Ok<PurgeResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// The store applies the patterns itself, and only an instance whose every execution is allowed is purged, so a
			// store that does not say it can is refused for a restricted caller before anything is sent.
			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}

			// Targeted by instance id, which is the only predicate that names an instance rather than describing one.
			//
			// TERMINAL STATUSES ONLY, and this is required, not cosmetic. An EMPTY status list does not mean
			// "no statuses" but "no status filter", which a store without its own guard reads as every instance, so it
			// would purge a RUNNING instance and destroy the history its next turn replays from. Naming the terminal set
			// is what makes the filter say what it means.
			//
			// UnixEpoch rather than DateTime.MinValue: Npgsql infers the wire type from DateTime.Kind, and MinValue
			// is Unspecified, so it would be sent as a plain timestamp and cast using the session time zone rather
			// than as an explicit UTC instant. Nothing is created before 1970, so this is an unbounded floor.
			WorkflowPurgeResult result = await store.PurgeInstancesAsync(
				new WorkflowPurgeFilter
				{
					InstanceIds = [instanceId],
					CreatedTimeFrom = DateTime.UnixEpoch,
					RuntimeStatus = _terminalStatuses,
					AllowedNamePatterns = allowedNamePatterns,
				},
				cancellationToken).ConfigureAwait(false);

			if (result.DeletedInstanceCount > 0)
			{
				return TypedResults.Ok(new PurgeResponse { DeletedInstanceCount = result.DeletedInstanceCount });
			}

			// Zero now has two meanings, and telling them apart is the caller's whole question: the instance was
			// never there, or it is still running and was deliberately spared. Reporting 404 for both would read as
			// "already gone" for an instance that is very much alive.
			WorkflowSnapshot? survivor = await store
				.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken)
				.ConfigureAwait(false);

			// The status is deliberately NOT reported. This endpoint requires the purge policy, not the read policy,
			// so naming the status would let a purge-only caller read instance state through DELETE: state it is
			// not authorized to query directly. "Not terminal" is the whole answer the caller is owed. It also
			// sidesteps a race: the re-read is not atomic with the purge, so any status named here may already be
			// stale by the time it is read.
			//
			// A restricted caller hears the conflict only for an instance it may see whole: the current execution and every
			// other one allowed, which is what the purge itself asked of the store. For any other the answer is the 404 of
			// an instance that is not there, so a hidden instance never answers with the conflict of a running one. The
			// purge is decided by the store in one step; only this answer is read afterwards, and a change between the two
			// can alter the answer, never what was purged.
			if (survivor is not null && allowedNamePatterns is not null && !await SeesEveryExecutionAsync(store, allowedNamePatterns, survivor, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			return survivor is null
				? TypedResults.NotFound()
				: TypedResults.Problem(
					$"Instance '{instanceId}' is not in a terminal state and was not purged. Terminate it first, or purge it once it completes.",
					statusCode: StatusCodes.Status409Conflict);
		})
		.WithName("PurgeWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Purges a single workflow instance and its history.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_PURGE);

		group.MapPost("/workflows/purge", static async Task<Results<Ok<PurgeResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowPurgeFilter filter,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (filter is null)
			{
				return TypedResults.Problem("A purge filter is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			// Same rule as the single-instance purge above: an empty or missing status list means "no
			// status filter", so a caller who forgot to set RuntimeStatus would silently purge more than they named,
			// on a store without its own guard RUNNING instances too, instead of getting an empty result. Requiring
			// every entry to be terminal closes that gap for the bulk route the same way naming the terminal set
			// closes it for the single-instance one.
			if (!IsTerminalOnly(filter.RuntimeStatus))
			{
				return TypedResults.Problem(
					"RuntimeStatus must name at least one status, and every status must be terminal " +
						$"({string.Join(", ", _terminalStatuses)}). An empty or missing list would purge running instances.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			if (filter.Limit < 0)
			{
				return TypedResults.Problem("Limit must not be negative.", statusCode: StatusCodes.Status400BadRequest);
			}

			// An empty list is a selection with nothing in it. Refused rather than answered with a count of zero, as the
			// entity cleanup route does; leaving the property out is how a caller purges by the other predicates alone.
			if (filter.InstanceIds is { Count: 0 })
			{
				return TypedResults.Problem(
					"InstanceIds must name at least one instance when supplied. Leave it out to purge by the other predicates alone.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			// Set here from what the caller may see, over whatever the body held: a restricted caller on a store that cannot apply
			// the patterns is refused, and an empty list purges nothing.
			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}

			WorkflowPurgeResult result = await store.PurgeInstancesAsync(filter with { AllowedNamePatterns = allowedNamePatterns }, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new PurgeResponse { DeletedInstanceCount = result.DeletedInstanceCount });
		})
		.WithName("PurgeWorkflows")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Purges every workflow instance matching a filter.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_PURGE);

		group.MapBulkControl();
		group.MapWorkflowRestart();
		group.MapWorkflowRerun();
	}

	/// <summary>Reports whether every execution of an instance is one a restricted caller may see.</summary>
	/// <param name="store">The state store to read the executions from.</param>
	/// <param name="patterns">The caller's name patterns.</param>
	/// <param name="current">The current execution of the instance, already read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with <see langword="false"/> when any execution is not allowed.</returns>
	/// <remarks>One more read by id, of every execution of the one instance, made only when a purge removed nothing.</remarks>
	private static async Task<bool> SeesEveryExecutionAsync(
		IWorkflowStateStore store,
		IReadOnlyList<string> patterns,
		WorkflowSnapshot current,
		CancellationToken cancellationToken)
	{
		if (!WorkflowNamePatterns.IsExecutionAllowed(patterns, current.Name, current.Instance.InstanceId))
		{
			return false;
		}

		IReadOnlyList<WorkflowSnapshot> executions = await store.GetAllExecutionStatesAsync(current.Instance.InstanceId, cancellationToken).ConfigureAwait(false);
		return executions.All(execution => WorkflowNamePatterns.IsExecutionAllowed(patterns, execution.Name, execution.Instance.InstanceId));
	}

	/// <summary>Decides whether a restricted caller may control an instance, before the control message is sent.</summary>
	/// <returns>
	/// A task completing with <see langword="null"/> to go on; otherwise the answer: <c>404</c> for an instance that is
	/// hidden or missing, as one answer so the two cannot be told apart, or <c>403</c> when the hub cannot say what the
	/// instance is called.
	/// </returns>
	/// <remarks>
	/// An unrestricted caller is never asked anything, so it keeps the answer of the engine, which accepts a message
	/// for an id that holds nothing; a restricted caller gets <c>404</c> for a missing id too. The check and the message
	/// are two steps: see the report for what the store does when the id changes hands between them.
	/// </remarks>
	private static async Task<Results<Accepted, NotFound, ProblemHttpResult>?> RefuseControlAsync(
		HttpContext context,
		string taskHub,
		string instanceId,
		CancellationToken cancellationToken)
	{
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is not { } patterns)
		{
			return null;
		}

		if (context.ResolveState(taskHub) is not { } state)
		{
			return NameFilteringUnavailable();
		}

		if (await IsExecutionVisibleAsync(state, patterns, instanceId, executionId: null, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		return TypedResults.NotFound();
	}

	/// <summary>Maps a control operation that queues a message and reports acceptance.</summary>
	/// <remarks>202 rather than 200 throughout: every one of these is a queued message, and 200 would tell a
	/// caller the instance has acted when it may still be mid-turn.</remarks>
	private static void MapControl(
		this RouteGroupBuilder group,
		string pattern,
		string name,
		string summary,
		string policy,
		Func<IWorkflowClient, string, string, CancellationToken, Task> operation)
		=> group.MapPost(pattern, async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				ControlRequest? request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
				{
					return TypedResults.NotFound();
				}

				if (await RefuseControlAsync(context, taskHub, instanceId, cancellationToken).ConfigureAwait(false) is { } refused)
				{
					return refused;
				}

				await operation(client, instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
				return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
			})
			.WithName(name)
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithSummary(summary)
			.RequireAuthorization(policy);
}
