// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// The names and versions of the orchestrations of the NETCONF pack, for a client that starts one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class NetConfOrchestrationNames
{
	/// <summary>The name of the orchestration that applies a confirmed change, reads it back and confirms or cancels it.</summary>
	public const string ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_NAME = "NetConf/ApplyWithVerification";

	/// <summary>The version of the <c>NetConf/ApplyWithVerification</c> orchestration.</summary>
	public const string ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_VERSION = "V1";
}
