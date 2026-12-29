// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>Maps the chat callback routes onto the chat route group.</summary>
internal static class WorkflowChatEndpoints
{
	/// <summary>Maps <c>POST slack</c>.</summary>
	/// <param name="group">The <c>chat</c> route group.</param>
	/// <param name="callback">What receives the interactions.</param>
	public static void MapSlackChatEndpoint(this RouteGroupBuilder group, SlackChatCallback callback)
	{
		// As a Delegate: a method that takes the context alone would be taken for a RequestDelegate, which drops the result.
		Delegate receive = callback.ReceiveAsync;
		group.MapPost("/slack", receive)
			.WithName("ReceiveSlackApprovalAction")
			.WithSummary("Receives a click on a Slack approval card, verified by its signature.")
			.WithMetadata(WebhookEndpointMarker.Instance)
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			// The sender is verified by the handler, so a host's fallback policy must not ask it for credentials of this API.
			.AllowAnonymous()
			.Produces(StatusCodes.Status200OK)
			.ProducesProblemCodes(
			[
				StatusCodes.Status401Unauthorized,
				StatusCodes.Status408RequestTimeout,
				StatusCodes.Status413PayloadTooLarge,
				StatusCodes.Status429TooManyRequests,
				StatusCodes.Status503ServiceUnavailable,
			]);
	}

	/// <summary>Maps <c>POST teams</c>.</summary>
	/// <param name="group">The <c>chat</c> route group.</param>
	/// <param name="callback">What receives the activities.</param>
	public static void MapTeamsChatEndpoint(this RouteGroupBuilder group, TeamsChatCallback callback)
	{
		// As a Delegate, for the reason given above.
		Delegate receive = callback.ReceiveAsync;
		group.MapPost("/teams", receive)
			.WithName("ReceiveTeamsApprovalAction")
			.WithSummary("Receives an activity of the Teams bot, verified by its Bot Connector token.")
			.WithMetadata(WebhookEndpointMarker.Instance, TeamsChatEndpointMarker.Instance)
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			// The sender is verified by the handler with the scheme of the bot, which no credential of this API satisfies.
			.AllowAnonymous()
			.Produces(StatusCodes.Status200OK)
			.ProducesProblemCodes(
			[
				StatusCodes.Status401Unauthorized,
				StatusCodes.Status403Forbidden,
				StatusCodes.Status408RequestTimeout,
				StatusCodes.Status413PayloadTooLarge,
				StatusCodes.Status429TooManyRequests,
				StatusCodes.Status503ServiceUnavailable,
			]);
	}
}
