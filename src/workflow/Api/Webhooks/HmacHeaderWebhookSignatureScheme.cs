// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>An HMAC in one header, as <see cref="WorkflowWebhookHmacOptions"/> describes it.</summary>
internal sealed class HmacHeaderWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "HmacHeader";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = [];

	/// <inheritdoc />
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadHeaders(request, out _, out _, out _);
	}

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!TryReadHeaders(request, out WorkflowWebhookHmacOptions? hmac, out string? signature, out string? timestamp))
		{
			return WorkflowWebhookVerification.Refused;
		}

		// Startup validation left exactly one {body}.
		string[] around = hmac.SignedContent.Replace("{timestamp}", timestamp, StringComparison.Ordinal).Split("{body}");
		byte[] content = WebhookSignatures.Compose(around[0], request.Body, around[1]);
		return WebhookSignatures.Matches(request.Secrets, content, [signature], hmac.Algorithm, hmac.Encoding)
			? WorkflowWebhookVerification.Verified(content)
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryReadHeaders(
		WorkflowWebhookRequest request,
		[NotNullWhen(true)] out WorkflowWebhookHmacOptions? hmac,
		[NotNullWhen(true)] out string? signature,
		out string? timestamp)
	{
		hmac = request.Hook.Hmac;
		signature = null;
		timestamp = null;
		if (hmac is null
			|| !WebhookSignatures.TryGetSingle(request.Headers, hmac.Header, out string? header)
			|| !header.StartsWith(hmac.Prefix, StringComparison.Ordinal))
		{
			return false;
		}

		if (hmac.SignedContent.Contains("{timestamp}", StringComparison.Ordinal)
			&& (hmac.TimestampHeader is null
				|| !WebhookSignatures.TryGetSingle(request.Headers, hmac.TimestampHeader, out timestamp)
				|| !WebhookSignatures.IsFresh(timestamp, request)))
		{
			return false;
		}

		signature = header[hmac.Prefix.Length..];
		return true;
	}
}
