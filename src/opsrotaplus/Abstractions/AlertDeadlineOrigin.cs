// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Where the deadline of an alert comes from.
/// </summary>
public enum AlertDeadlineOrigin
{
	/// <summary>The deadline source named it for the linked ticket.</summary>
	Ticket,

	/// <summary>It was computed from the SLA target of the assignment group and severity.</summary>
	SlaTarget
}
