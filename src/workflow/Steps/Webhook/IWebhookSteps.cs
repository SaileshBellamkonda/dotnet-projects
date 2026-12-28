// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>Workflow steps that send webhooks through named connections.</summary>
public interface IWebhookSteps
{
	/// <summary>Posts a JSON body through a connection, signed with the secret of the connection.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status of the answer.</returns>
	/// <exception cref="StepFailureException">
	/// The connection, the path, a header, the message identifier or the signing secret cannot be used, or the request fails or is answered outside the 2xx range.
	/// </exception>
	[Step(Name = "Webhook/Send", Version = "V1", Label = "Send a webhook",
		Description = "Posts a signed JSON body through a named connection.", ConnectionsMarked = true)]
	Task<WebhookSendResultV1> SendV1Async(WebhookSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
