// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
		.WithSummary("Asks for a finished execution to be run again from one of its tasks.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);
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
