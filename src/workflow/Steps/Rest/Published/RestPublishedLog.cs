// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>What a worker logs about published connectors: names, versions and reasons, never a document or a setting.</summary>
internal static partial class RestPublishedLog
{
	[LoggerMessage(EventId = 2321, Level = LogLevel.Warning, Message = "The published step '{Step}' may not use the connection '{Connection}': {Reason}.")]
	public static partial void ConnectionRefused(ILogger logger, string step, string connection, string reason);

	[LoggerMessage(EventId = 2322, Level = LogLevel.Warning, Message = "The published connector '{Connector}' version {Version} did not run: {Reason}")]
	public static partial void VersionRefused(ILogger logger, string connector, int version, string reason);

	[LoggerMessage(EventId = 2323, Level = LogLevel.Warning, Message = "The published connector '{Connector}' version {Version} is not listed: {Reason}")]
	public static partial void VersionNotListed(ILogger logger, string connector, int version, string reason);

	[LoggerMessage(EventId = 2324, Level = LogLevel.Warning, Message = "The operation '{Operation}' of the published connector '{Connector}' version {Version} is not listed: the step catalogue cannot hold its name or schema.")]
	public static partial void StepNotListed(ILogger logger, string connector, int version, string operation);
}
