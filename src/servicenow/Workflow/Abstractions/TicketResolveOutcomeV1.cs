// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Reports what became of one duplicate ticket when it was resolved.
/// </summary>
/// <param name="Id">The ticket number of the duplicate (<see cref="TicketRecordV1.Id"/>).</param>
/// <param name="Group">The assignment group of the duplicate.</param>
/// <param name="PrimaryId">The ticket number of the primary ticket that the duplicate duplicates.</param>
/// <param name="Status">Whether the duplicate was resolved.</param>
/// <remarks>
/// The outcome is a value, not an exception: a ticket that cannot be updated is reported as <see cref="TicketResolveStatus.Failed"/>
/// with an <see cref="ErrorCode"/>, and the other tickets of its batch are still resolved.
/// </remarks>
public record TicketResolveOutcomeV1(string Id, string Group, string PrimaryId, TicketResolveStatus Status)
{
	/// <summary>
	/// Gets or sets the code that describes the failure.
	/// </summary>
	/// <value>A <c>ServiceNowWorkflowConstants.ERROR_*</c> code, or <see langword="null"/> when <see cref="Status"/> is not <see cref="TicketResolveStatus.Failed"/>.</value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets a short, bounded description of the failure. It never contains ticket content.
	/// </summary>
	/// <value>A message of at most <see cref="ServiceNowWorkflowConstants.MAX_ERROR_LENGTH"/> characters, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }
}
