// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>The log message of an audit sink that is called without the trail, with the event id 18150.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshAuditSinkLog
{
	[LocalizedLoggerMessage(18150, LogLevel.Error, "An audit sink failed, so what it was told of is refused. Error type: {ErrorType}.")]
	public static partial void SinkFailed(ILogger? logger, string errorType);
}
