// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The <c>v0</c> signature of Slack over the request timestamp and the body.</summary>
internal sealed class SlackWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "Slack";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["X-Slack-Signature"];

	/// <inheritdoc />
	/// <remarks>An event callback names the kind of its event inside <c>event</c>.</remarks>
	public string? GetEventType(IHeaderDictionary headers, JsonNode? body)
		=> WebhookSignatures.ReadType(body) is "event_callback" ? WebhookSignatures.ReadType(body!["event"]) : WebhookSignatures.ReadType(body);

	/// <inheritdoc />
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadHeaders(request, out _, out _);
	}

	/// <inheritdoc />
	/// <remarks>A retry is signed with its own time, so the delivery is named by the <c>event_id</c> of the body.</remarks>
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!TryReadHeaders(request, out string? timestamp, out string? signature))
		{
			return WorkflowWebhookVerification.Refused;
		}

		byte[] content = WebhookSignatures.Compose($"v0:{timestamp}:", request.Body);
		return WebhookSignatures.Matches(request.Secrets, content, [signature])
			? WorkflowWebhookVerification.Verified(WebhookSignatures.IdentifyByMember(request.Body, "event_id"))
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryReadHeaders(WorkflowWebhookRequest request, [NotNullWhen(true)] out string? timestamp, [NotNullWhen(true)] out string? signature)
	{
		signature = null;
		if (!WebhookSignatures.TryGetSingle(request.Headers, "X-Slack-Request-Timestamp", out timestamp)
			|| !WebhookSignatures.IsFresh(timestamp, request)
			|| !WebhookSignatures.TryGetSingle(request.Headers, "X-Slack-Signature", out string? header)
			|| !header.StartsWith("v0=", StringComparison.Ordinal))
		{
			return false;
		}

		signature = header["v0=".Length..];
		return true;
	}
}
