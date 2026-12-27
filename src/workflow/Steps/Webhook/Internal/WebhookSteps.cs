// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Webhook.Internal;

/// <summary>Runs the steps of <see cref="IWebhookSteps"/>.</summary>
internal sealed class WebhookSteps : IWebhookSteps
{
	/// <inheritdoc />
	public Task<WebhookSendResultV1> SendV1Async(WebhookSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
