// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// What a delivery check found.
/// </summary>
public enum DeliveryOutcomeV1
{
	/// <summary>The provider reports that the page arrived.</summary>
	Delivered,

	/// <summary>The provider reports that the page did not arrive.</summary>
	Failed,

	/// <summary>The provider cannot tell yet, or the channel cannot be checked.</summary>
	Unknown,

	/// <summary>The alert holds another run number than the one that asked.</summary>
	Superseded
}
