// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Represents the lifecycle status of a workflow instance's execution.
/// </summary>
/// <remarks>
/// Member spellings and order are a deliberate wire-format carve-out: the PostgreSQL store keeps a status as its member
/// name in a text column, and the <c>CHECK</c> constraints <c>chk_instances_run_status</c> and
/// <c>chk_executions_run_status</c> (<c>database/postgresql/workflow.pgsql</c>) allow these exact names, so a rename
/// here is a persisted-schema-breaking change, not just a code-style choice. The enum type's own name is not
/// pinned; only the eight member spellings are.
/// The type-level <see cref="JsonConverterAttribute"/> makes the string contract self-declared, so any caller
/// serializing this enum gets the pinned spellings without needing to configure a converter separately.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowStatus
{
	/// <summary>The instance is actively executing.</summary>
	Running,

	/// <summary>The instance finished executing successfully.</summary>
	Completed,

	/// <summary>The instance completed one execution and started a new one via continue-as-new.</summary>
	ContinuedAsNew,

	/// <summary>The instance finished executing with an unhandled failure.</summary>
	Failed,

	/// <summary>The instance was canceled before it finished executing.</summary>
	Canceled,

	/// <summary>The instance was terminated by an explicit termination request.</summary>
	Terminated,

	/// <summary>The instance has been created but has not yet started executing.</summary>
	Pending,

	/// <summary>The instance's execution is temporarily paused.</summary>
	Suspended,
}
