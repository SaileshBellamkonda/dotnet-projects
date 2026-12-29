// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <content>Reading a body, and for a signed hook verifying it, at a bounded cost.</content>
internal sealed partial class WebhookReceiver
{
	/// <summary>Reads the body up to the limit of the hook and, where the signature covers it, verifies the delivery.</summary>
	/// <remarks>
	/// A token hook was verified from its headers already. For the others, what arrives counts against one budget for all such
	/// deliveries until this one is judged, and has to arrive in time.
	/// </remarks>
	private async Task<Received> ReceiveBodyAsync(HttpRequest http, WebhookHook hook, WorkflowWebhookRequest request, CancellationToken cancellationToken)
	{
		bool unverified = !hook.Scheme.VerifiesHeadersOnly;
		using BoundedBody read = await _bodies.ReadAsync(http, hook.Options.MaxBodyBytes, unverified, cancellationToken).ConfigureAwait(false);
		if (read.Refusal is { } refusal)
		{
			return new Received(refusal);
		}

		byte[] body = read.Bytes;
		if (!unverified)
		{
			return new Received(null, body, body);
		}

		WorkflowWebhookVerification verification = hook.Verify(request.WithBody(body));
		return verification.IsVerified
			? new Received(null, body, verification.DeliveryIdentity)
			: new Received(StatusCodes.Status401Unauthorized);
	}

	/// <summary>A body that was read, or why it was not.</summary>
	/// <param name="Refusal">The status of a refused delivery, or <see langword="null"/>.</param>
	/// <param name="Body">The body.</param>
	/// <param name="Identity">What names the delivery.</param>
	private readonly record struct Received(int? Refusal, byte[]? Body = null, ReadOnlyMemory<byte> Identity = default);
}
