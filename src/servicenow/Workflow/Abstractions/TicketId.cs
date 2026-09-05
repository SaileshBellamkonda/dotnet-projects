// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Represents a composite, strongly-typed unique identifier for a ticket in an ITSM (IT Service Management) system.
/// </summary>
/// <param name="TicketType">The classification or category of the ticket (e.g., incident, change, problem).</param>
/// <param name="Id">The unique identifier of the ticket within the ITSM system.</param>
/// <remarks>
/// <para>
/// The <see cref="TicketId"/> record encapsulates both the ticket type and the ticket's unique identifier, enabling precise referencing, traceability, and integration across multiple ITSM platforms and automation workflows.
/// </para>
/// <para>
/// Key capabilities:
/// <list type="bullet">
///   <item>Supports multi-system integration by combining type and ID</item>
///   <item>Facilitates mapping between external ITSM systems (ServiceNow, Jira, BMC Remedy)</item>
///   <item>Enables strong typing and validation for ticket references</item>
///   <item>Implements value-based equality for use as dictionary keys</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var ticketId = new TicketId("incident", "INC123456");
/// var str = ticketId.ToString(); // "incident:INC123456"
/// </code>
/// </example>
public record class TicketId(string TicketType, string Id)
{
	/// <summary>
	/// Returns a string representation of the ticket identifier in the format "{TicketType}:{Id}".
	/// </summary>
	/// <returns>
	/// A <see cref="string"/> combining the ticket type and ID, separated by a colon.
	/// </returns>
	/// <remarks>
	/// Useful for logging, debugging, and serialization scenarios.
	/// </remarks>
	public override string ToString() => $"{TicketType}:{Id}";
}
