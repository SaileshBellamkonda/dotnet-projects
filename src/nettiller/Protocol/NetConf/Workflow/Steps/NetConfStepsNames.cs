// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The names that the NETCONF pack gives the step contribution registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class NetConfStepsNames
{
	/// <summary>The pack name, the first segment of every step name.</summary>
	public const string PACK = "NetConf";

	/// <summary>The owner that the registry records: the full name of the assembly of the protocol package.</summary>
	public const string OWNER = "GoldBull.NetTiller.Protocol.NetConf";
}
