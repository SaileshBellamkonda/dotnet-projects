// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Internal;

// Maps what the store returns to the wire records of the client.
internal static class Responses
{
	public static UserResponse From(User user) => new()
	{
		Id = user.Id,
		UserId = user.UserId,
		FullName = user.FullName,
		Email = user.Email,
		Phone = user.Phone,
		Metadata = user.Metadata,
		IsActive = user.IsActive,
		CreatedAt = user.CreatedAt,
		UpdatedAt = user.UpdatedAt
	};

	public static GroupResponse From(Group group) => new()
	{
		Id = group.Id,
		Name = group.Name,
		Description = group.Description,
		Metadata = group.Metadata,
		IsActive = group.IsActive,
		CreatedAt = group.CreatedAt,
		UpdatedAt = group.UpdatedAt
	};

	public static AssignmentGroupResponse From(AssignmentGroup group) => new()
	{
		Id = group.Id,
		GroupId = group.GroupId,
		GroupName = group.GroupName,
		Description = group.Description,
		Metadata = group.Metadata,
		IsActive = group.IsActive,
		CreatedAt = group.CreatedAt,
		UpdatedAt = group.UpdatedAt
	};

	public static ShiftResponse From(ShiftRoster shift) => new()
	{
		Id = shift.Id,
		AssignmentGroupId = shift.AssignmentGroupId,
		UserId = shift.UserId,
		Priority = shift.Priority,
		StartTime = shift.StartTime,
		EndTime = shift.EndTime,
		IsVirtual = shift.IsVirtual,
		Metadata = shift.Metadata,
		CreatedAt = shift.CreatedAt,
		UpdatedAt = shift.UpdatedAt
	};

	public static OnCallResponse OnCall(ShiftRoster shift) => new()
	{
		AssignmentGroupId = shift.AssignmentGroupId,
		ShiftId = shift.Id,
		UserId = shift.UserId,
		Priority = shift.Priority,
		StartTime = shift.StartTime,
		EndTime = shift.EndTime,
		IsVirtual = shift.IsVirtual
	};

	public static OnCallResponse OnCall(OnCallOverride item) => new()
	{
		AssignmentGroupId = item.AssignmentGroupId,
		OverrideId = item.Id,
		ReplacedUserId = item.ReplacedUserId,
		UserId = item.UserId,
		StartTime = item.StartTime,
		EndTime = item.EndTime,
		IsVirtual = false
	};

	public static ScheduleSegmentResponse From(OnCallStretch stretch) => new()
	{
		AssignmentGroupId = stretch.AssignmentGroupId,
		UserId = stretch.UserId,
		StartTime = stretch.Start,
		EndTime = stretch.End,
		ShiftId = stretch.Shift?.Id,
		OverrideId = stretch.Override?.Id,
		ReplacedUserId = stretch.Override?.ReplacedUserId,
		Priority = stretch.Shift?.Priority
	};

	public static CalendarFeedResponse From(CalendarFeed feed) => new()
	{
		Id = feed.Id,
		SubjectKind = feed.SubjectKind == CalendarFeedSubjectKind.User ? "user" : "group",
		SubjectId = feed.SubjectId,
		CreatedBy = feed.CreatedBy,
		CreatedAt = feed.CreatedAt,
		RevokedAt = feed.RevokedAt
	};

	public static OverrideResponse From(OnCallOverride item) => new()
	{
		Id = item.Id,
		AssignmentGroupId = item.AssignmentGroupId,
		ReplacedUserId = item.ReplacedUserId,
		UserId = item.UserId,
		StartTime = item.StartTime,
		EndTime = item.EndTime,
		Reason = item.Reason,
		NotifiedAt = item.NotifiedAt,
		CancelledAt = item.CancelledAt,
		CancelledBy = item.CancelledBy,
		CreatedAt = item.CreatedAt,
		CreatedBy = item.CreatedBy
	};

	public static EscalationLevelResponse From(EscalationMatrix level) => new()
	{
		Id = level.Id,
		AssignmentGroupId = level.AssignmentGroupId,
		Level = level.Level,
		DelaySeconds = level.DelaySeconds,
		Action = level.Action.ToString(),
		TargetUserId = level.TargetUserId,
		TargetGroupId = level.TargetGroupId,
		TargetOnCall = level.TargetOnCall,
		NotificationType = level.NotificationType?.ToString(),
		Conditions = level.Conditions,
		IsActive = level.IsActive,
		CreatedAt = level.CreatedAt,
		UpdatedAt = level.UpdatedAt
	};

	public static AlertResponse From(Alert alert) => new()
	{
		Id = alert.Id,
		AssignmentGroupId = alert.AssignmentGroupId,
		DedupKey = alert.DedupKey,
		Status = alert.Status.ToString(),
		RunNumber = alert.RunNumber,
		Severity = alert.Severity.ToString(),
		Data = alert.Data,
		TicketReference = alert.TicketReference,
		AssigneeUserId = alert.AssigneeUserId,
		OpenedAt = alert.OpenedAt,
		AcknowledgedAt = alert.AcknowledgedAt,
		AcknowledgedByUserId = alert.AcknowledgedBy?.UserId,
		AcknowledgedByName = alert.AcknowledgedBy?.Name,
		ResolvedAt = alert.ResolvedAt,
		ResolvedByUserId = alert.ResolvedBy?.UserId,
		ResolvedByName = alert.ResolvedBy?.Name,
		Deadline = new AlertDeadlineResponse
		{
			ResolveBy = alert.Deadline.ResolveBy,
			Origin = alert.Deadline.Origin?.ToString(),
			OnHoldSince = alert.Deadline.OnHoldSince,
			HeldSeconds = alert.Deadline.HeldSeconds
		}
	};

	public static AlertDetailsResponse From(AlertDetails details) => new()
	{
		Alert = From(details.Alert),
		History =
		[
			.. details.History.Select(static entry => new AlertHistoryEntryResponse
			{
				Kind = entry.Event.Kind.ToString(),
				RunNumber = entry.Event.RunNumber,
				ActorUserId = entry.Event.ActorUserId,
				Detail = entry.Event.Detail,
				RecordedAt = entry.RecordedAt
			})
		]
	};

	public static SlaTargetResponse From(SlaTarget target) => new()
	{
		Id = target.Id,
		AssignmentGroupId = target.AssignmentGroupId,
		Severity = target.Severity.ToString(),
		ResolveMinutes = target.ResolveMinutes,
		WarnPercent = target.WarnPercent,
		IsActive = target.IsActive,
		CreatedAt = target.CreatedAt,
		UpdatedAt = target.UpdatedAt
	};

	public static AutomationRuleResponse From(AutomationRule rule) => new()
	{
		Id = rule.Id,
		Description = rule.Description,
		Order = rule.Order,
		Conditions = rule.Conditions,
		Tool = rule.Tool.ToString(),
		ToolConfig = rule.ToolConfig,
		IsActive = rule.IsActive,
		Metadata = rule.Metadata,
		CreatedAt = rule.CreatedAt,
		UpdatedAt = rule.UpdatedAt
	};
}
