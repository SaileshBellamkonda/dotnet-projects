// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>Source-generated logging of what a worker cannot say about its steps and workflows.</summary>
internal static partial class CatalogLog
{
	[LoggerMessage(EventId = 1310, Level = LogLevel.Warning, Message = "No schema can be derived for the step '{StepName}', version '{Version}'; it is published without what failed.")]
	public static partial void StepSchemaNotDerived(ILogger logger, string stepName, string version, Exception exception);

	[LoggerMessage(EventId = 1311, Level = LogLevel.Warning, Message = "The input schema of '{Name}' does not show every secret and connection mark of its types, so it is not published as having its connections marked.")]
	public static partial void ConnectionMarksHidden(ILogger logger, string name);

	[LoggerMessage(EventId = 1312, Level = LogLevel.Warning, Message = "Workflow worker '{WorkerId}' could not read a step catalogue source; it keeps publishing what the source last listed, and no further failure of the source is logged until it succeeds.")]
	public static partial void StepCatalogSourceFailed(ILogger logger, string workerId, Exception exception);
}
