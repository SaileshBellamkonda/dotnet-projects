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

/// <content>Running a finished execution again from one of its tasks, and previewing what that would do.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>The problem-details member that names why a run again was refused.</summary>
	private const string REFUSAL_PROBLEM_MEMBER = "refusal";

	/// <summary>Maps running again from a task, and its preview.</summary>
	/// <remarks>
	/// Both answer a refusal with the same problem response, since the client makes the same plan for both. Sending requires
	/// the control policy. The preview requires the read policy as well, since what it lists is read from the history.
	/// </remarks>
	private static void MapWorkflowRerun(this RouteGroupBuilder group)
	{
		group.MapGet("/workflows/{instanceId}/rerun/preview", static async Task<Results<Ok<RerunPreviewResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string expectedExecutionId,
			long sequenceNumber,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(expectedExecutionId))
			{
				return ExpectedExecutionIdRequired();
			}

			(bool hidden, ProblemHttpResult? notAllowed) = await CheckRerunAsync(context, taskHub, instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false);
			if (hidden)
			{
				return TypedResults.NotFound();
			}

			if (notAllowed is not null)
			{
				return notAllowed;
			}

			WorkflowRerunPlan plan;
			try
			{
				plan = await client.PlanRerunAsync(instanceId, expectedExecutionId, sequenceNumber, cancellationToken).ConfigureAwait(false);
			}
			catch (NotSupportedException exception)
			{
				// A host's own IWorkflowClient that never implemented the member.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status501NotImplemented);
			}
			catch (WorkflowStoreConfigurationException exception)
			{
				return RerunStoreUnavailable(context, exception, instanceId);
			}

			if (plan.Refusal is not { } refusal)
			{
				return TypedResults.Ok(RerunPreviewResponse.From(plan));
			}

			return refusal == WorkflowRerunRefusal.InstanceNotFound
				? TypedResults.NotFound()
				: RerunRefused(refusal, plan.RefusalReason);
		})
		.WithName("PreviewRerunWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
		.WithSummary("Reports what running a finished execution again from one of its tasks would do, without doing it.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL);

		group.MapPost("/workflows/{instanceId}/rerun", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			RerunWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(request?.ExpectedExecutionId))
			{
				return ExpectedExecutionIdRequired();
			}

			(bool hidden, ProblemHttpResult? notAllowed) = await CheckRerunAsync(context, taskHub, instanceId, request.ExpectedExecutionId, cancellationToken).ConfigureAwait(false);
			if (hidden)
			{
				return TypedResults.NotFound();
			}

			if (notAllowed is not null)
			{
				return notAllowed;
			}

			try
			{
				await client
					.RerunFromAsync(instanceId, request.ExpectedExecutionId, request.SequenceNumber, request.Reason ?? string.Empty, cancellationToken)
					.ConfigureAwait(false);
			}
			catch (WorkflowRerunRefusedException exception)
			{
				return exception.Refusal == WorkflowRerunRefusal.InstanceNotFound
					? TypedResults.NotFound()
					: RerunRefused(exception.Refusal, exception.Message);
			}
			catch (NotSupportedException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status501NotImplemented);
			}
			catch (WorkflowStoreConfigurationException exception)
			{
				// The HTTP store learns only on sending that its server cannot deliver the request.
				return RerunStoreUnavailable(context, exception, instanceId);
			}

			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("RerunWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
		.WithSummary("Asks for a finished execution to be run again from one of its tasks.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);
	}

	/// <summary>Decides whether a caller may run an execution of an instance again, or read its preview.</summary>
	/// <returns>
	/// A task completing with whether the route answers as for a missing instance, and otherwise with the refusal it gives,
	/// or <see langword="null"/> when the caller may go on.
	/// </returns>
	/// <remarks>
	/// The event relay is refused to every caller, so the name of the execution the route names is read for every caller. A
	/// hub whose store holds no state cannot tell that name, and an unrestricted caller's request then goes to the client.
	/// <para>
	/// For a restricted caller the instance and that execution must both be allowed: an older execution may carry another
	/// name than the current one when the id was reused. An execution that is not there is left to the client, which
	/// refuses it as it does for any caller; a hidden or missing instance is the plain 404 the client gives for one that is
	/// not there. A run again keeps the instance and its name: the request carries no name.
	/// </para>
	/// </remarks>
	private static async Task<(bool Hidden, ProblemHttpResult? Refusal)> CheckRerunAsync(
		HttpContext context,
		string taskHub,
		string instanceId,
		string expectedExecutionId,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
		if (context.ResolveState(taskHub) is not { } state)
		{
			return (false, patterns is null ? null : NameFilteringUnavailable());
		}

		try
		{
			if (patterns is not null
				&& !await IsExecutionVisibleAsync(state, patterns, instanceId, executionId: null, cancellationToken).ConfigureAwait(false))
			{
				return (true, null);
			}

			WorkflowSnapshot? named = await state.GetWorkflowStateAsync(instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false);
			if (named is null)
			{
				return (false, null);
			}

			if (patterns is not null && !WorkflowNamePatterns.IsExecutionAllowed(patterns, named.Name, named.Instance.InstanceId))
			{
				return (true, null);
			}

			if (IsConnectorTestName(named.Name))
			{
				return (false, TypedResults.Problem($"Instance '{instanceId}' tested a connector; run the test again instead.", statusCode: StatusCodes.Status409Conflict));
			}

			return (false, IsEventRelayName(named.Name)
				? TypedResults.Problem($"Instance '{instanceId}' relayed an event; raise the event on the instance instead.", statusCode: StatusCodes.Status409Conflict)
				: null);
		}
		catch (WorkflowStoreConfigurationException exception)
		{
			return (false, RerunStoreUnavailable(context, exception, instanceId));
		}
	}

	private static ProblemHttpResult ExpectedExecutionIdRequired()
		=> TypedResults.Problem("An expectedExecutionId is required: the execution the task was picked in.", statusCode: StatusCodes.Status400BadRequest);

	/// <summary>Describes a refusal: <c>501</c> when the deployment lacks the capability, <c>409</c> otherwise.</summary>
	private static ProblemHttpResult RerunRefused(WorkflowRerunRefusal? refusal, string? detail)
	{
		int statusCode = refusal is WorkflowRerunRefusal.RerunUnsupported or WorkflowRerunRefusal.ApprovalsUnsupported
			? StatusCodes.Status501NotImplemented
			: StatusCodes.Status409Conflict;
		Dictionary<string, object?> members = new(StringComparer.Ordinal);
		if (refusal is { } known)
		{
			members[REFUSAL_PROBLEM_MEMBER] = known.ToString();
		}

		return TypedResults.Problem(detail, statusCode: statusCode, extensions: members);
	}

	/// <summary>Reports a store that cannot take the request as it is set up, keeping the provider's own text to the log.</summary>
	private static ProblemHttpResult RerunStoreUnavailable(HttpContext context, WorkflowStoreConfigurationException exception, string instanceId)
	{
		ILogger logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(WorkflowEndpoints));
		LogRerunStoreUnavailable(logger, exception, instanceId);

		return TypedResults.Problem(
			"The workflow store of this task hub is not set up to run an execution again; nothing was sent. The server log says why.",
			statusCode: StatusCodes.Status501NotImplemented);
	}

	[LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The workflow store cannot run instance '{InstanceId}' again.")]
	private static partial void LogRerunStoreUnavailable(ILogger logger, Exception exception, string instanceId);
}
