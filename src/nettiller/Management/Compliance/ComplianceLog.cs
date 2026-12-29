// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Management.Compliance;

internal static partial class ComplianceLog
{
	[LoggerMessage(EventId = ComplianceLogBlock.REPORT_WRITTEN, Level = LogLevel.Debug, Message = "Wrote the compliance report of key {IdempotencyKey}.")]
	public static partial void ReportWritten(ILogger logger, string idempotencyKey);
}
