// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Reading the rows

	private async Task<Visibility> ReadVisibilityAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT PENDING_AT, VISIBLE_AT FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					throw new InvalidOperationException($"The row of '{instanceId}' does not exist.");
				}

				return new Visibility(
					await reader.IsDBNullAsync(0, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(0),
					await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(1));
			}
		}
	}

	/// <summary>Counts rows with a statement that takes <c>@hub</c> and <c>@id</c>.</summary>
	private async Task<long> CountAsync(string sql, string id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", id);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	/// <summary>Counts rows with a statement that takes <c>@hub</c> only.</summary>
	private async Task<long> CountForHubAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	private async Task<long> CountMessagesWithPayloadAsync(string payload, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND PAYLOAD = @payload");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("payload", payload);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	private async Task<string?> ScalarStringAsync(string sql, string id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", id);
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
		}
	}

	private async Task<bool> InstanceExistsAsync(string instanceId, CancellationToken cancellationToken)
		=> await CountAsync("SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id", instanceId, cancellationToken).ConfigureAwait(false) > 0;

	#endregion

	#region Requests

	/// <summary>A time an hour ago, to the millisecond, which the database stores exactly: earlier than anything the routines stamp now.</summary>
	private static DateTime PastInstant()
	{
		DateTime past = DateTime.UtcNow.AddHours(-1);
		return new DateTime(past.Ticks - (past.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = START_PAYLOAD,
		DedupeStatuses = [],
	};

	private static WorkflowOutboundMessage EventMessage(string targetInstanceId, DateTime availableAt) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = EVENT_PAYLOAD,
		AvailableAt = availableAt,
	};

	/// <summary>A message that starts its target, as a send does that creates an instance under a caller-chosen id.</summary>
	private static WorkflowOutboundMessage StartMessage(string targetInstanceId, string executionId, DateTime availableAt) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = EVENT_PAYLOAD,
		AvailableAt = availableAt,
		TargetInstanceBootstrap = NewBootstrap(WORKFLOW_NAME, executionId),
	};

	/// <summary>A signal to an entity with a bootstrap, which is how the engine sends one, since its sender cannot know whether the entity exists.</summary>
	private static WorkflowOutboundMessage EntitySignal(string entityId) => new()
	{
		TargetInstanceId = entityId,
		Payload = EVENT_PAYLOAD,
		TargetInstanceBootstrap = NewBootstrap(ENTITY_TYPE_NAME, Guid.NewGuid().ToString("N")),
	};

	private static WorkflowInstanceBootstrap NewBootstrap(string name, string executionId) => new()
	{
		ExecutionId = executionId,
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = name,
		Version = VERSION,
	};

	private static WorkflowStoreCheckpoint BuildCheckpoint(
		WorkflowClaim claim,
		IReadOnlyList<WorkflowOutboundMessage> workflowMessages,
		IReadOnlyList<WorkflowOutboundMessage> stepMessages,
		string? customStatus) => new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = workflowMessages,
			TimerMessages = [],
			StepMessages = stepMessages,
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = WORKFLOW_NAME,
				Version = VERSION,
				Status = WorkflowStatus.Running,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CustomStatus = customStatus,
			},
		};

	#endregion
}
