// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What sort of thing a worker's registration runs.</summary>
/// <remarks>Steps are not listed: only a workflow can be started and only an entity addressed from outside a workflow.</remarks>
[JsonConverter(typeof(JsonStringEnumConverter<WorkflowDefinitionKind>))]
public enum WorkflowDefinitionKind
{
	/// <summary>A workflow, which can be started.</summary>
	Workflow,

	/// <summary>A durable entity, which can be signalled and called.</summary>
	Entity,
}
