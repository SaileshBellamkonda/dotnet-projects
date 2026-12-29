// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>
/// The shortest secret a built-in scheme accepts. Whoever holds one signed delivery can try keys against it away from the
/// receiver, and a token can be tried against the receiver, so a short secret accepts nothing.
/// </summary>
/// <remarks>A scheme of the host judges its own secrets.</remarks>
internal interface IWebhookSecretRule
{
	/// <summary>Gets what an accepted secret is, for the log.</summary>
	string Requirement => "a key of at least 16 bytes";

	/// <summary>Checks whether a secret is long enough to be used.</summary>
	/// <param name="secret">The secret.</param>
	/// <returns><see langword="true"/> when the scheme uses it.</returns>
	bool Accepts(string secret) => WebhookSignatures.IsLongEnough(secret);
}
