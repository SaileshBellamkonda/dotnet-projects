// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The reason codes of a rejected message. A code holds no part of the message.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowTriggerReasons
{
	/// <summary>The body is neither empty nor JSON within the depth limit.</summary>
	public const string INVALID_BODY = "invalid-body";

	/// <summary>The body is larger than <see cref="WorkflowTriggerOptions.MaxBodyBytes"/>.</summary>
	public const string TOO_LARGE = "too-large";

	/// <summary>The message has neither a key from the expression nor a message id.</summary>
	public const string NO_KEY = "no-key";

	/// <summary>An expression of the subscription failed on this message.</summary>
	public const string EXPRESSION_FAILED = "expression-failed";

	/// <summary>The instance id the message gives is not allowed, or is that of an entity.</summary>
	public const string INVALID_INSTANCE_ID = "invalid-instance-id";

	/// <summary>The addressed instance belongs to another workflow.</summary>
	public const string OTHER_WORKFLOW = "other-workflow";

	/// <summary>The target instance of the event does not exist.</summary>
	public const string TARGET_NOT_FOUND = "target-not-found";

	/// <summary>The target instance of the event is in a final state.</summary>
	public const string TARGET_FINISHED = "target-finished";

	/// <summary>The workflow client refused to start an instance for this message.</summary>
	public const string START_REFUSED = "start-refused";

	/// <summary>Handling the message failed as often as it may be tried.</summary>
	public const string DISPATCH_FAILED = "dispatch-failed";
}
