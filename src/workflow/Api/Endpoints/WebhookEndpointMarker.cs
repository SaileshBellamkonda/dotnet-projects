// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Marks a route that carries no authorization policy because it verifies a signature or a token of the sender itself,
/// which a disabled authorization does not switch off. The endpoint coverage tests accept it in place of a policy.
/// </summary>
internal sealed class WebhookEndpointMarker
{
	/// <summary>Gets the one instance.</summary>
	public static WebhookEndpointMarker Instance { get; } = new();
}
