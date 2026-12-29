// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Which finished runs the host removes, and when.</summary>
internal static class HostRetention
{
	/// <summary>Removes completed runs after 14 days. A failed run stays until somebody removes it.</summary>
	/// <remarks>A failed intake or escalation is the record of a page that may have been lost.</remarks>
	public static void Configure(WorkflowStoreMaintenanceOptions options)
	{
		options.TerminalRetention = TimeSpan.FromDays(14);
		options.PurgeStatuses = [WorkflowStatus.Completed];
	}
}
