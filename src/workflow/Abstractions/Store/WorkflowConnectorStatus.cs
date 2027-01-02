// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Where a published connector version stands.</summary>
/// <remarks>
/// A status moves one way only: from <see cref="Active"/> to <see cref="Retired"/> or <see cref="Blocked"/>, and from
/// <see cref="Retired"/> to <see cref="Blocked"/>.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<WorkflowConnectorStatus>))]
public enum WorkflowConnectorStatus
{
	/// <summary>The version is offered in the step catalogue and runs.</summary>
	Active,

	/// <summary>The version is no longer offered in the step catalogue and still runs, so that running instances finish.</summary>
	Retired,

	/// <summary>The version no longer runs.</summary>
	Blocked,
}
