// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Identifies which device configuration to read.
/// </summary>
/// <remarks>
/// <para>
/// The value of <see cref="DeviceGetConfigRequestV2.Source"/> and of the source of a configuration snapshot. It is a contract type with its own values, and the step
/// translates it to the Core enumeration of the same meaning, so the contracts stay independent of Core.
/// </para>
/// </remarks>
/// <seealso cref="DeviceGetConfigRequestV2"/>
public enum DeviceConfigSource
{
	/// <summary>The running (active) configuration.</summary>
	Running = 0,

	/// <summary>The startup (persisted) configuration.</summary>
	Startup = 1,
}
