// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;

namespace GoldBull.OpsRotaPlus.Workflow.TicketSla;

/// <summary>
/// What connects the ticket system: the escalation asks it for the deadline of a ticket, again and again and from any
/// worker, so it only reads. It answers <see langword="null"/> only when there is no such ticket, and throws when it cannot
/// tell, which keeps the last known deadline in force.
/// </summary>
/// <param name="clients">Makes the client of the ticket system.</param>
internal sealed class TicketDeadlineSource(IHttpClientFactory clients) : IOpsRotaPlusAlertDeadlineSource
{
	/// <summary>The name of the client, whose address is the ticket system.</summary>
	public const string CLIENT = "Tickets";

	/// <inheritdoc/>
	public async Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(ticketReference);

		using HttpClient client = clients.CreateClient(CLIENT);
		using HttpResponseMessage response = await client.GetAsync(
			new Uri($"ticket-system/{Uri.EscapeDataString(ticketReference)}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		response.EnsureSuccessStatusCode();
		Ticket ticket = (await response.Content.ReadFromJsonAsync<Ticket>(cancellationToken).ConfigureAwait(false))!;
		return new AlertTicketDeadline { ResolveBy = ticket.DueAt, OnHold = ticket.OnHold };
	}
}
