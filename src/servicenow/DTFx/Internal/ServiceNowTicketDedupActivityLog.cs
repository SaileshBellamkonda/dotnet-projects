// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.ServiceNow.DTFx.Internal;

/// <summary>
/// Source-generated log messages of the ServiceNow ticket-dedup activities.
/// </summary>
/// <remarks>
/// <para>
/// A failed ServiceNow call is reported exactly once, here. The messages carry the table, the HTTP status and the paging offset, which are
/// bounded values. They never carry an assignment group, a filter, a ticket field, an update body, a response body or an exception message,
/// because any of those can quote ticket content or a caller's query.
/// </para>
/// </remarks>
internal static partial class ServiceNowTicketDedupActivityLog
{
	/// <summary>Logs that the ticket query of one assignment group finished.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="table">The ServiceNow table.</param>
	/// <param name="rows">The number of rows read.</param>
	/// <param name="pages">The number of pages requested.</param>
	[LoggerMessage(LogLevel.Debug, "ServiceNow ticket query finished. Table={table}, Rows={rows}, Pages={pages}.")]
	internal static partial void QueryFinished(ILogger logger, string table, int rows, int pages);

	/// <summary>Logs that ServiceNow answered a ticket query page with a failure status.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="table">The ServiceNow table.</param>
	/// <param name="statusCode">The HTTP status code.</param>
	/// <param name="offset">The offset of the page.</param>
	[LoggerMessage(LogLevel.Warning, "ServiceNow ticket query was rejected. Table={table}, Status={statusCode}, Offset={offset}.")]
	internal static partial void QueryRejected(ILogger logger, string table, int statusCode, int offset);

	/// <summary>Logs that a ticket query page failed with an exception.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	/// <param name="table">The ServiceNow table.</param>
	/// <param name="offset">The offset of the page.</param>
	[LoggerMessage(LogLevel.Error, "ServiceNow ticket query failed with an exception. Table={table}, Offset={offset}.")]
	internal static partial void QueryException(ILogger logger, Exception exception, string table, int offset);

	/// <summary>Logs that ServiceNow answered a ticket update with a failure status.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="table">The ServiceNow table.</param>
	/// <param name="statusCode">The HTTP status code.</param>
	[LoggerMessage(LogLevel.Warning, "ServiceNow ticket update was rejected. Table={table}, Status={statusCode}.")]
	internal static partial void ResolveRejected(ILogger logger, string table, int statusCode);

	/// <summary>Logs that a ticket update succeeded but its response body could not be read.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="table">The ServiceNow table.</param>
	[LoggerMessage(LogLevel.Warning, "ServiceNow ticket update succeeded but its response could not be read. Table={table}.")]
	internal static partial void ResolveResponseUnreadable(ILogger logger, string table);

	/// <summary>Logs that a ticket update failed with an exception.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	/// <param name="table">The ServiceNow table.</param>
	[LoggerMessage(LogLevel.Error, "ServiceNow ticket update failed with an exception. Table={table}.")]
	internal static partial void ResolveException(ILogger logger, Exception exception, string table);
}
