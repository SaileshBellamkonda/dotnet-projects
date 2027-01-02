// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

// The metadata of every record that goes over the wire, so that the client also works trimmed and compiled ahead of time.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AlertDeadlineResponse))]
[JsonSerializable(typeof(AlertDetailsResponse))]
[JsonSerializable(typeof(AlertHistoryEntryResponse))]
[JsonSerializable(typeof(AlertPageResponse))]
[JsonSerializable(typeof(AlertResponse))]
[JsonSerializable(typeof(AlertStatusChangeResponse))]
[JsonSerializable(typeof(AssignmentGroupResponse))]
[JsonSerializable(typeof(AutomationRuleResponse))]
[JsonSerializable(typeof(CreateAssignmentGroupRequest))]
[JsonSerializable(typeof(CreateAutomationRuleRequest))]
[JsonSerializable(typeof(CreateEscalationLevelRequest))]
[JsonSerializable(typeof(CreateGroupRequest))]
[JsonSerializable(typeof(CreateOverrideRequest))]
[JsonSerializable(typeof(CreateShiftRequest))]
[JsonSerializable(typeof(CreateSlaTargetRequest))]
[JsonSerializable(typeof(CreateUserRequest))]
[JsonSerializable(typeof(CreatedResponse))]
[JsonSerializable(typeof(EscalationLevelResponse))]
[JsonSerializable(typeof(GroupResponse))]
[JsonSerializable(typeof(LinkTicketRequest))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(OnCallResponse))]
[JsonSerializable(typeof(OpenAlertRequest))]
[JsonSerializable(typeof(OpenAlertResponse))]
[JsonSerializable(typeof(OverrideResponse))]
[JsonSerializable(typeof(ReassignAlertRequest))]
[JsonSerializable(typeof(ShiftResponse))]
[JsonSerializable(typeof(SlaTargetResponse))]
[JsonSerializable(typeof(UpdateAssignmentGroupRequest))]
[JsonSerializable(typeof(UpdateAutomationRuleRequest))]
[JsonSerializable(typeof(UpdateEscalationLevelRequest))]
[JsonSerializable(typeof(UpdateGroupRequest))]
[JsonSerializable(typeof(UpdateShiftRequest))]
[JsonSerializable(typeof(UpdateSlaTargetRequest))]
[JsonSerializable(typeof(UpdateUserRequest))]
[JsonSerializable(typeof(UserResponse))]
[JsonSerializable(typeof(ListResponse<UserResponse>))]
[JsonSerializable(typeof(ListResponse<GroupResponse>))]
[JsonSerializable(typeof(ListResponse<AssignmentGroupResponse>))]
[JsonSerializable(typeof(ListResponse<ShiftResponse>))]
[JsonSerializable(typeof(ListResponse<EscalationLevelResponse>))]
[JsonSerializable(typeof(ListResponse<AutomationRuleResponse>))]
[JsonSerializable(typeof(ListResponse<OnCallResponse>))]
[JsonSerializable(typeof(ListResponse<OverrideResponse>))]
[JsonSerializable(typeof(ScheduleSegmentResponse))]
[JsonSerializable(typeof(ListResponse<ScheduleSegmentResponse>))]
[JsonSerializable(typeof(CreateCalendarFeedRequest))]
[JsonSerializable(typeof(CalendarFeedResponse))]
[JsonSerializable(typeof(ListResponse<CalendarFeedResponse>))]
[JsonSerializable(typeof(CreatedCalendarFeedResponse))]
[JsonSerializable(typeof(ListResponse<SlaTargetResponse>))]
internal sealed partial class OpsRotaPlusApiJsonContext : JsonSerializerContext;
