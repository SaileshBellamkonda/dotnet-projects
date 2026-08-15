// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown into a workflow whose durable-entity call did not complete.
/// </summary>
/// <remarks>
/// Faults the caller's awaiter rather than resolving it, so a failed call is something workflow code can
/// <c>catch</c> exactly as it would a failed step. The alternative — resolving with a default — would let a
/// workflow proceed on a value the entity never produced.
/// </remarks>
public sealed class EntityCallFailedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="EntityCallFailedException"/> class.</summary>
	/// <param name="taskScheduledId">The scheduled call's event id.</param>
	/// <param name="instanceId">The entity instance that was called.</param>
	/// <param name="operationName">The operation that was called.</param>
	/// <param name="reason">A short, human-readable failure reason.</param>
	/// <param name="failureDetails">The structured details of the failure, if any.</param>
	public EntityCallFailedException(int taskScheduledId, string instanceId, string operationName, string reason, FailureDetails? failureDetails = null)
		: base($"Entity '{instanceId}' operation '{operationName}' (scheduled id {taskScheduledId}) failed: {reason}")
	{
		TaskScheduledId = taskScheduledId;
		InstanceId = instanceId;
		OperationName = operationName;
		Reason = reason;
		FailureDetails = failureDetails;
	}

	/// <summary>Initializes a new instance of the <see cref="EntityCallFailedException"/> class.</summary>
	public EntityCallFailedException()
		: base("A durable-entity call failed.")
	{
		InstanceId = string.Empty;
		OperationName = string.Empty;
		Reason = string.Empty;
	}

	/// <summary>Initializes a new instance of the <see cref="EntityCallFailedException"/> class.</summary>
	/// <param name="message">The exception message.</param>
	public EntityCallFailedException(string message)
		: base(message)
	{
		InstanceId = string.Empty;
		OperationName = string.Empty;
		Reason = string.Empty;
	}

	/// <summary>Initializes a new instance of the <see cref="EntityCallFailedException"/> class.</summary>
	/// <param name="message">The exception message.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public EntityCallFailedException(string message, Exception innerException)
		: base(message, innerException)
	{
		InstanceId = string.Empty;
		OperationName = string.Empty;
		Reason = string.Empty;
	}

	/// <summary>Gets the scheduled call's event id.</summary>
	public int TaskScheduledId { get; }

	/// <summary>Gets the entity instance that was called.</summary>
	public string InstanceId { get; }

	/// <summary>Gets the operation that was called.</summary>
	public string OperationName { get; }

	/// <summary>Gets a short, human-readable failure reason.</summary>
	public string Reason { get; }

	/// <summary>Gets the structured details of the failure, if the entity reported any.</summary>
	public FailureDetails? FailureDetails { get; }
}
