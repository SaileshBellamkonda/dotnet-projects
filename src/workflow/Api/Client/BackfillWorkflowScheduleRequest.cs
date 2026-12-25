// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks for the due times of a past range to be started.</summary>
public sealed record BackfillWorkflowScheduleRequest
{
	/// <summary>Gets the start of the range in UTC, included.</summary>
	public required DateTime From { get; init; }

	/// <summary>Gets the end of the range in UTC, included, and not after now.</summary>
	public required DateTime To { get; init; }
}
