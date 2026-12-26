// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Webhooks;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The symmetric signature of the Standard Webhooks specification.</summary>
internal sealed class StandardWebhooksSignatureScheme : IWorkflowWebhookSignatureScheme
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "StandardWebhooks";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["webhook-signature"];

	/// <inheritdoc />
	public string? GetEventType(IHeaderDictionary headers, JsonNode? body) => WebhookSignatures.ReadType(body);

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!WebhookSignatures.TryGetSingle(request.Headers, "webhook-id", out string? id)
			|| !WebhookSignatures.TryGetSingle(request.Headers, "webhook-timestamp", out string? timestamp)
			|| !WebhookSignatures.IsFresh(timestamp, request)
			|| !WebhookSignatures.TryGetSingle(request.Headers, "webhook-signature", out string? signatures))
		{
			return WorkflowWebhookVerification.Refused;
		}

		bool matched = false;
		foreach (string secret in request.Secrets)
		{
			try
			{
				matched |= secret.Length > 0 && StandardWebhookSignature.Verify(secret, id, timestamp, request.Body.Span, signatures);
			}
			catch (FormatException)
			{
				// A secret that is no key verifies nothing; the other one of a rotation still can.
			}
		}

		return matched
			? WorkflowWebhookVerification.Verified(WebhookSignatures.Compose($"{id}.{timestamp}.", request.Body))
			: WorkflowWebhookVerification.Refused;
	}
}
