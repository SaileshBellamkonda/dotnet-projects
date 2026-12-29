// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>What the demo says about itself.</summary>
internal static partial class DemoLog
{
	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The demo runs on a PostgreSQL container of its own, which is removed when it stops: no data survives. Set Demo:PostgreSql:ConnectionString to keep it.")]
	public static partial void DatabaseInContainer(ILogger logger);

	[LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "The demo runs on the database of Demo:PostgreSql:ConnectionString.")]
	public static partial void DatabaseGiven(ILogger logger);

	[LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "An approval waits for the group '{GroupName}': {Description}")]
	public static partial void ApprovalWaits(ILogger logger, string groupName, string description);

	[LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Approval {ApprovalId} is closed.")]
	public static partial void ApprovalClosed(ILogger logger, string approvalId);

	[LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Fake service: {Action} ({Subject}).")]
	public static partial void FakeCall(ILogger logger, string action, string subject);

	[LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "The workflow demo is ready. Screens: {UiAddress} - REST API: {ApiAddress}. Press Ctrl+C to stop it.")]
	public static partial void Ready(ILogger logger, string uiAddress, string apiAddress);

	[LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "Started {InstanceId} ({Workflow}) to have something to look at.")]
	public static partial void Seeded(ILogger logger, string instanceId, string workflow);

	[LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "The demo keeps its workflows in the memory of this process: nothing survives a stop.")]
	public static partial void StoreInMemory(ILogger logger);

	[LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Created the schedule {ScheduleId} of {Workflow} to have something to look at.")]
	public static partial void Scheduled(ILogger logger, string scheduleId, string workflow);

	[LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Chat approvals are on. Point the tunnel that Slack or Teams calls at {Address}, which serves the chat callbacks only.")]
	public static partial void ChatReady(ILogger logger, string address);
}
