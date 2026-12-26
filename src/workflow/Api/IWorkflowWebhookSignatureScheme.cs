// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Verifies the deliveries of one kind of webhook sender.
/// </summary>
/// <remarks>
/// The built-in schemes are <c>GitHub</c>, <c>Slack</c>, <c>Stripe</c>, <c>StandardWebhooks</c>, <c>HmacHeader</c>, <c>Bearer</c>
/// and <c>Basic</c>. A host registers its own as a service; one with the name of a built-in scheme replaces it, and two of one
/// name stop the host.
/// <para>
/// An implementation is used by many requests at once. It compares signatures and tokens in fixed time, accepts every secret
/// it is given, so that both work during a rotation, and neither logs nor returns a secret.
/// </para>
/// </remarks>
public interface IWorkflowWebhookSignatureScheme
{
	/// <summary>Gets the value of <c>Scheme</c> that selects this scheme, compared without case.</summary>
	string Name { get; }

	/// <summary>Gets the request headers that carry secrets or signatures.</summary>
	/// <value>A hook that names one of them in its header allow list stops the host, and none of them is copied into a delivery.</value>
	IReadOnlyList<string> SecretHeaders { get; }

	/// <summary>Gets a value indicating whether a delivery is verified from its headers alone, so before its body is read.</summary>
	/// <value>
	/// <see langword="true"/> for a token scheme: <see cref="Verify"/> gets an empty body, the delivery key is computed over the
	/// body, and the request is refused over plain HTTP unless the hook allows it.
	/// </value>
	bool VerifiesHeadersOnly => false;

	/// <summary>Judges from the headers alone whether a delivery can verify, before its secrets are read and its body arrives.</summary>
	/// <param name="request">The delivery, with no body and no secrets yet.</param>
	/// <returns><see langword="false"/> when a header the scheme needs is missing, misshapen or outside the tolerance.</returns>
	/// <remarks>Only <see cref="Verify"/> accepts a delivery. The default accepts every set of headers.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	bool CheckHeaders(WorkflowWebhookRequest request) => true;

	/// <summary>Verifies one delivery.</summary>
	/// <param name="request">The delivery and the secrets of the hook.</param>
	/// <returns>The verdict, with the content the signature covers.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	WorkflowWebhookVerification Verify(WorkflowWebhookRequest request);

	/// <summary>Reads the kind of event the sender names.</summary>
	/// <param name="headers">The request headers.</param>
	/// <param name="body">The parsed body.</param>
	/// <returns>The kind of event, or <see langword="null"/> when the sender names none.</returns>
	/// <remarks>Only asked for a delivery that was verified. The value is not necessarily covered by the signature.</remarks>
	string? GetEventType(IHeaderDictionary headers, JsonNode? body) => null;
}
