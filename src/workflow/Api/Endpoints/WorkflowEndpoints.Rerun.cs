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

			switch (await CheckRerunAsync(context, taskHub, instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false))
			{
				case RerunCheck.Hidden:
					return TypedResults.NotFound();
				case RerunCheck.Unavailable:
					return NameFilteringUnavailable();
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

			switch (await CheckRerunAsync(context, taskHub, instanceId, request.ExpectedExecutionId, cancellationToken).ConfigureAwait(false))
			{
				case RerunCheck.Hidden:
					return TypedResults.NotFound();
				case RerunCheck.Unavailable:
					return NameFilteringUnavailable();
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

	/// <summary>What the name check decided for a run again or its preview.</summary>
	private enum RerunCheck
	{
		/// <summary>The caller may go on.</summary>
		Proceed,

		/// <summary>The instance or the execution is not one the caller may see, or the instance is not there.</summary>
		Hidden,

		/// <summary>The hub cannot say what the instance is called, so a restricted caller cannot be served.</summary>
		Unavailable,
	}

	/// <summary>Decides whether a restricted caller may run an execution of an instance again, or read its preview.</summary>
	/// <returns>A task completing with what to do.</returns>
	/// <remarks>
	/// The instance and the execution the route names must both be allowed: an older execution may carry another name
	/// than the current one when the id was reused. An execution that is not there is left to the client, which refuses
	/// it as it does for any caller; a hidden or missing instance is the plain 404 the client gives for one that is not
	/// there. A run again keeps the instance and its name: the request carries no name.
	/// </remarks>
	private static async Task<RerunCheck> CheckRerunAsync(
		HttpContext context,
		string taskHub,
		string instanceId,
		string expectedExecutionId,
		CancellationToken cancellationToken)
	{
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is not { } patterns)
		{
			return RerunCheck.Proceed;
		}

		if (context.ResolveState(taskHub) is not { } state)
		{
			return RerunCheck.Unavailable;
		}

		if (!await IsExecutionVisibleAsync(state, patterns, instanceId, executionId: null, cancellationToken).ConfigureAwait(false))
		{
			return RerunCheck.Hidden;
		}

		WorkflowSnapshot? named = await state.GetWorkflowStateAsync(instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false);
		return named is not null && !WorkflowNamePatterns.IsExecutionAllowed(patterns, named.Name, named.Instance.InstanceId)
			? RerunCheck.Hidden
			: RerunCheck.Proceed;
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
