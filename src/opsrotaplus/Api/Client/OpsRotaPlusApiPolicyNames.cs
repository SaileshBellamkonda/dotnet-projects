// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The names of the authorization policies of the OpsRotaPlus API, shared by the API and by anything that shows what a
/// caller may do.
/// </summary>
/// <remarks>
/// By default each policy requires an authenticated caller with the scope of the same name. One set of rights serves
/// every team: who may manage may manage every group.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repository's UPPER_SNAKE_CASE convention for const fields.")]
public static class OpsRotaPlusApiPolicyNames
{
	/// <summary>Reading schedules, levels, SLA targets, users and alerts.</summary>
	public const string READ = "opsrotaplus.read";

	/// <summary>Opening, acknowledging, resolving and reassigning alerts and refreshing their deadline.</summary>
	public const string RESPOND = "opsrotaplus.respond";

	/// <summary>Changing groups, shifts, escalation levels and SLA targets, and linking a ticket.</summary>
	public const string MANAGE = "opsrotaplus.manage";

	/// <summary>Changing users, and everything about automation rules.</summary>
	public const string ADMIN = "opsrotaplus.admin";

	/// <summary>Gets every policy name.</summary>
	/// <value>The four policy names.</value>
	public static IReadOnlyList<string> All { get; } = [READ, RESPOND, MANAGE, ADMIN];
}
