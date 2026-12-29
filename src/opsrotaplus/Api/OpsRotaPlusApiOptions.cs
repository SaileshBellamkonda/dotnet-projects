// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The settings of the OpsRotaPlus API.
/// </summary>
public sealed class OpsRotaPlusApiOptions
{
	/// <summary>Gets or sets the token claim that holds the <c>UserId</c> of the signed in user.</summary>
	/// <value>The claim type. The default is <c>sub</c>.</value>
	/// <remarks>
	/// The value of the claim is the audit actor of every change and the actor of alert changes. A request that changes
	/// something and lacks the claim is refused.
	/// </remarks>
	public string UserClaimType { get; set; } = "sub";

	/// <summary>Gets or sets how many requests of one address the acknowledge link answers in a minute.</summary>
	/// <value>The limit per address. The default is 30.</value>
	public int AcknowledgeRequestsPerAddressPerMinute { get; set; } = 30;

	/// <summary>Gets or sets how many requests the acknowledge link answers in a minute, from all addresses together.</summary>
	/// <value>The limit for all addresses. The default is 6000.</value>
	public int AcknowledgeRequestsPerMinute { get; set; } = 6000;
}
