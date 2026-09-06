// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Where the text comes from that a <see cref="DetectionSignature"/> is matched against.
/// </summary>
public enum DetectionSource
{
	/// <summary>The reply to a command that detection sends (<see cref="DetectionSignature.Command"/>).</summary>
	Command = 0,

	/// <summary>The text the device printed when the session opened, before anything was sent: a banner or a welcome line. Costs no command, and does not depend on how the device answers one.</summary>
	LoginText = 1,
}
