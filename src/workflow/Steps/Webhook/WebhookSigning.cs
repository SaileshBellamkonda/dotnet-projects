// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>How <c>Webhook/Send</c> signs a request with the <c>SigningSecret</c> of its connection.</summary>
public enum WebhookSigning
{
	/// <summary>The headers <c>webhook-id</c>, <c>webhook-timestamp</c> and <c>webhook-signature</c> of the Standard Webhooks specification.</summary>
	StandardWebhooks,

	/// <summary>The <c>X-Hub-Signature-256</c> header of GitHub: <c>sha256=</c> and the HMAC-SHA256 of the body.</summary>
	GitHub,

	/// <summary>No signature, so no secret is read.</summary>
	None,
}
