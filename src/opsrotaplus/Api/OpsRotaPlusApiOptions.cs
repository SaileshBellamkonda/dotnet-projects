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

	/// <summary>Gets or sets the address under which people outside reach this host, which calendar feed addresses start with.</summary>
	/// <value>An absolute https address, or <see langword="null"/>, without which no calendar feed can be created.</value>
	/// <remarks>It is a setting, not read from the request, so that a forged host header cannot put another host into an address.</remarks>
	public Uri? PublicBaseAddress { get; set; }

	/// <summary>Gets or sets how many requests of one address the calendar feeds answer in a minute.</summary>
	/// <value>The limit per address. The default is 60.</value>
	public int CalendarRequestsPerAddressPerMinute { get; set; } = 60;

	/// <summary>Gets or sets how many requests the calendar feeds answer in a minute, from all addresses together.</summary>
	/// <value>The limit for all addresses. The default is 6000.</value>
	public int CalendarRequestsPerMinute { get; set; } = 6000;
}
