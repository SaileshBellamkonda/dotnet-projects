// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What a <see cref="SetupStep"/> is for, when the engine needs to know beyond running it.
/// </summary>
/// <remarks>
/// The role lets code that is not preparing a session find the step: detection probes run the paging step before they ask a device anything, and a transcript or a cleanup can say which
/// command changed the terminal.
/// </remarks>
public enum SetupStepRole
{
	/// <summary>The step has no role beyond being run.</summary>
	Other = 0,

	/// <summary>The step turns off output paging. A platform has at most one.</summary>
	Paging = 1,

	/// <summary>The step sets the terminal width so that output is not wrapped. A platform has at most one.</summary>
	Width = 2,
}
