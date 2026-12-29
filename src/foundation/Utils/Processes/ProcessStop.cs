// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>How <see cref="ProcessRunner"/> ended a program that did not end by itself.</summary>
public enum ProcessStop
{
	/// <summary>The program ended by itself.</summary>
	None,

	/// <summary>The program was asked to stop and ended within the grace period.</summary>
	Graceful,

	/// <summary>The program and its descendants were killed.</summary>
	Killed,
}
