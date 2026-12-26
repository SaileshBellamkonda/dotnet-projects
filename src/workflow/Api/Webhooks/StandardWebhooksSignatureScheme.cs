// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Webhooks;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The symmetric signature of the Standard Webhooks specification.</summary>
internal sealed class StandardWebhooksSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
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
	public string Requirement => "a base64 key of at least 16 bytes";

	/// <inheritdoc />
	public bool Accepts(string secret) => WebhookSignatures.IsLongEnoughInBase64(secret);

	/// <inheritdoc />
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadHeaders(request, out _, out _, out _);
	}

	/// <inheritdoc />
	/// <remarks>
	/// A retry repeats <c>webhook-id</c> and is signed with its own time, so the delivery is named by the identifier and the
	/// body.
	/// </remarks>
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!TryReadHeaders(request, out string? id, out string? timestamp, out string? signatures))
		{
			return WorkflowWebhookVerification.Refused;
		}

		bool matched = false;
		foreach (string secret in request.Secrets)
		{
			// A secret that is no key, or a short one, verifies nothing; the other one of a rotation still can.
			matched |= Accepts(secret) && StandardWebhookSignature.Verify(secret, id, timestamp, request.Body.Span, signatures);
		}

		// An identifier that verifies holds no full stop, so the two parts cannot run into each other.
		return matched
			? WorkflowWebhookVerification.Verified(WebhookSignatures.Compose($"{id}.", request.Body))
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryReadHeaders(
		WorkflowWebhookRequest request,
		[NotNullWhen(true)] out string? id,
		[NotNullWhen(true)] out string? timestamp,
		[NotNullWhen(true)] out string? signatures)
	{
		timestamp = null;
		signatures = null;
		return WebhookSignatures.TryGetSingle(request.Headers, "webhook-id", out id)
			&& WebhookSignatures.TryGetSingle(request.Headers, "webhook-timestamp", out timestamp)
			&& WebhookSignatures.IsFresh(timestamp, request)
			&& WebhookSignatures.TryGetSingle(request.Headers, "webhook-signature", out signatures);
	}
}
