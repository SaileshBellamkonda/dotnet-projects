// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.OpsRotaPlus.Workflow.TicketSla;

/// <summary>A ticket of the stand-in ticket system.</summary>
/// <param name="Id">Its number, such as <c>INC-1001</c>.</param>
/// <param name="Title">What it is about.</param>
/// <param name="DueAt">When it has to be resolved, in UTC.</param>
/// <param name="OnHold">Whether the clock is stopped, as while a ticket waits for its caller.</param>
/// <param name="AlertId">The alert raised for it.</param>
internal sealed record Ticket(string Id, string Title, DateTime DueAt, bool OnHold, Guid AlertId);

/// <summary>What stands in for the ticket system of a company: a list of tickets with their due times.</summary>
internal sealed class TicketSystem
{
	private readonly ConcurrentDictionary<string, Ticket> _tickets = new(StringComparer.Ordinal);

	private int _last = 1000;

	/// <summary>Gets the number of the next ticket.</summary>
	/// <returns>The number.</returns>
	public string NextId() => $"INC-{Interlocked.Increment(ref _last)}";

	/// <summary>Keeps a ticket, new or changed.</summary>
	/// <param name="ticket">The ticket.</param>
	public void Save(Ticket ticket) => _tickets[ticket.Id] = ticket;

	/// <summary>Finds a ticket.</summary>
	/// <param name="id">Its number.</param>
	/// <returns>The ticket, or <see langword="null"/>.</returns>
	public Ticket? Find(string id) => _tickets.GetValueOrDefault(id);
}
