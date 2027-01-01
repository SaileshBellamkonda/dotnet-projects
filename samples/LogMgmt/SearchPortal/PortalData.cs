// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

using Npgsql;

namespace GoldBull.LogMgmt.SearchPortal;

/// <summary>The made-up entries to search, and the audit of the searches.</summary>
internal static class PortalData
{
	public static IReadOnlyList<LogEntry> Entries(DateTimeOffset now) =>
	[
		Entry(PortalUsers.Shop, now.AddMinutes(-5), "Information", "Order 1001 placed"),
		Entry(PortalUsers.Shop, now.AddMinutes(-4), "Error", "Order 1002 failed", "System.TimeoutException: the stock service did not answer"),
		Entry(PortalUsers.Billing, now.AddMinutes(-3), "Warning", "Invoice 77 is overdue"),
	];

	// The log API has no route for the audit, so the sample reads the table itself.
	public static void MapAudit(IEndpointRouteBuilder endpoints, NpgsqlDataSource dataSource)
		=> endpoints.MapGet("/sample/audit", async (CancellationToken cancellationToken) =>
		{
			List<PortalAudit> audits = [];
			NpgsqlCommand command = dataSource.CreateCommand(
				"SELECT actor, row_count, filter::text FROM logging.query_audit ORDER BY created_at DESC LIMIT 50");
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						audits.Add(new PortalAudit(reader.GetString(0), reader.GetInt32(1), reader.GetString(2)));
					}
				}
			}

			return Results.Ok(audits);
		}).RequireAuthorization(Api.LogMgmtApiPolicyNames.READ_SENSITIVE);

	private static LogEntry Entry(Guid application, DateTimeOffset time, string level, string message, string? exception = null) => new()
	{
		ApplicationId = application,
		Timestamp = time,
		Level = level,
		Message = message,
		Exception = exception,
	};
}

/// <summary>One recorded search or read.</summary>
internal sealed record PortalAudit(string Actor, int RowCount, string Filter);
