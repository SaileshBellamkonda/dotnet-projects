// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>A user name and a token as <c>Authorization: Basic</c>, for a sender that cannot sign.</summary>
internal sealed class BasicWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "Basic";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["Authorization"];

	/// <inheritdoc />
	public bool VerifiesHeadersOnly => true;

	/// <inheritdoc />
	public string Requirement => WebhookTokens.REQUIREMENT;

	/// <inheritdoc />
	public bool Accepts(string secret) => WebhookTokens.IsLongEnough(secret);

	/// <inheritdoc />
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return WebhookTokens.TryGetAuthorization(request.Headers, "Basic", out _);
	}

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.Hook.UserName is not { } userName
			|| !WebhookTokens.TryGetAuthorization(request.Headers, "Basic", out string? encoded)
			|| !TryDecode(encoded, out string? presented)
			|| presented.IndexOf(':', StringComparison.Ordinal) is not (>= 0 and var colon))
		{
			return WorkflowWebhookVerification.Refused;
		}

		// Both are judged, so the time taken does not tell which one was wrong.
		bool user = CryptographicOperations.FixedTimeEquals(WebhookTokens.Hash(presented[..colon]), WebhookTokens.Hash(userName));
		bool token = WebhookTokens.Matches(request.Secrets, presented[(colon + 1)..]);
		return user & token
			? WorkflowWebhookVerification.Verified(request.Body)
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryDecode(string encoded, [NotNullWhen(true)] out string? decoded)
	{
		byte[] bytes = new byte[encoded.Length];
		decoded = Convert.TryFromBase64String(encoded, bytes, out int length) ? Encoding.UTF8.GetString(bytes, 0, length) : null;
		return decoded is not null;
	}
}
