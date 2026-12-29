// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>Maps the webhook route onto a task-hub-scoped route group.</summary>
internal static class WebhookEndpoints
{
	/// <summary>Maps <c>POST webhooks/{hook}</c>.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <param name="receiver">What receives the deliveries.</param>
	public static void MapWebhookEndpoints(this RouteGroupBuilder group, WebhookReceiver receiver)
	{
		group.MapPost("/webhooks/{hook}", (HttpContext context, string taskHub, string hook) => receiver.ReceiveAsync(context, taskHub, hook))
			.WithName("ReceiveWebhook")
			.WithSummary("Receives one delivery of a configured webhook, verified by its signature or token.")
			.WithMetadata(WebhookEndpointMarker.Instance)
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			// The sender is verified by the handler, so a host's fallback policy must not ask it for credentials of this API.
			.AllowAnonymous()
			.Produces(StatusCodes.Status200OK)
			.Produces(StatusCodes.Status202Accepted)
			.ProducesProblemCodes(
			[
				StatusCodes.Status401Unauthorized,
				StatusCodes.Status404NotFound,
				StatusCodes.Status408RequestTimeout,
				StatusCodes.Status413PayloadTooLarge,
				StatusCodes.Status415UnsupportedMediaType,
				StatusCodes.Status422UnprocessableEntity,
				StatusCodes.Status429TooManyRequests,
				StatusCodes.Status501NotImplemented,
				StatusCodes.Status503ServiceUnavailable,
			]);
	}
}
