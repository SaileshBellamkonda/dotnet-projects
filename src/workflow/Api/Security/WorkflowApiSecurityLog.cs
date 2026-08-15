// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Log messages the Workflow API's security layer emits.
/// </summary>
/// <remarks>Source-generated, mirroring <c>Engine.EngineLog</c>'s own convention.</remarks>
internal static partial class WorkflowApiSecurityLog
{
	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "A static API key matched by secret was refused because it does not authorize task hub '{TaskHub}'.")]
	public static partial void StaticApiKeyHubMismatch(ILogger logger, string taskHub);
}
