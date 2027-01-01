// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>Invented records the fakes answer with.</summary>
internal static class Samples
{
	public static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");

	public static readonly Guid OtherId = Guid.Parse("66666666-7777-8888-9999-aaaaaaaaaaaa");

	public static readonly DateTime Time = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

	public static User User(string userId = "alice", Guid? id = null)
		=> new() { Id = id ?? Id, UserId = userId, Email = $"{userId}@example.com", Metadata = new JsonObject(), IsActive = true, CreatedAt = Time, UpdatedAt = Time };

	public static Group Group(string name = "ops", Guid? id = null)
		=> new() { Id = id ?? Id, Name = name, Metadata = new JsonObject(), IsActive = true, CreatedAt = Time, UpdatedAt = Time };

	public static AssignmentGroup AssignmentGroup(string name = "network", Guid? id = null, bool active = true)
		=> new() { Id = id ?? Id, GroupId = name, GroupName = name, Metadata = new JsonObject(), IsActive = active, LastRrIndex = 0, CreatedAt = Time, UpdatedAt = Time };

	public static ShiftRoster Shift(Guid? userId = null, int priority = 1)
		=> new()
		{
			Id = Id,
			AssignmentGroupId = Id,
			UserId = userId ?? Id,
			Priority = priority,
			StartTime = Time,
			EndTime = Time.AddHours(8),
			IsVirtual = false,
			Metadata = new JsonObject(),
			CreatedAt = Time,
			UpdatedAt = Time
		};

	public static OnCallOverride Override(Guid? replaced = null, Guid? userId = null, Guid? id = null, DateTime? cancelledAt = null)
		=> new()
		{
			Id = id ?? Id,
			AssignmentGroupId = Id,
			ReplacedUserId = replaced,
			UserId = userId ?? OtherId,
			StartTime = Time,
			EndTime = Time.AddHours(8),
			CancelledAt = cancelledAt,
			CreatedAt = Time,
			CreatedBy = "alice"
		};

	public static EscalationMatrix Level(int level = 1)
		=> new()
		{
			Id = Id,
			AssignmentGroupId = Id,
			Level = level,
			DelaySeconds = 60,
			Action = EscalationAction.Notify,
			TargetOnCall = true,
			Conditions = new JsonObject(),
			IsActive = true,
			CreatedAt = Time,
			UpdatedAt = Time
		};

	public static AutomationRule Rule(int order = 1)
		=> new()
		{
			Id = Id,
			Order = order,
			Conditions = new JsonObject(),
			Tool = AutomationTool.Workflow,
			ToolConfig = new JsonObject(),
			IsActive = true,
			Metadata = new JsonObject(),
			CreatedAt = Time,
			UpdatedAt = Time
		};
}
