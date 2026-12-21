// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The names that the Durable Task satellite of the RESTCONF pack registers with: the pack, and the owner that a clash message shows.
/// </summary>
/// <remarks>
/// <para>
/// The owner is a constant, never read from a type at run time, so the package stays trimmable. It is the full name of the base package of the pack, the assembly of the pack core (<c>NetTiller.Protocol.RestConf</c>), and not the name of the assembly that
/// declares the verb: NetTiller.Core keeps one owner for each pack in a service collection, whatever the kind of the work and whichever engine registers it, so every satellite of the pack passes the same owner. The workflow satellite of the pack
/// passes the same value, and a host that adds both satellites registers both without a clash, while a package that is not part of the pack cannot register under it. A test compares the constant with the name of the assembly of the pack core. The pack is
/// the first segment of the name of every activity of the satellite. It is <c>RestConf</c>, as the activities are named, although the name of the protocol package has two words.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class RestConfActivitiesNames
{
	/// <summary>The pack of the RESTCONF activities: the first segment of the name of its activities.</summary>
	public const string PACK = "RestConf";

	/// <summary>The owner that the satellite passes with every registration: the full name of the base package of the pack (the assembly of the pack core), which every satellite of the pack passes, because a pack has one owner.</summary>
	public const string OWNER = "GoldBull.NetTiller.Protocol.RestConf";
}
