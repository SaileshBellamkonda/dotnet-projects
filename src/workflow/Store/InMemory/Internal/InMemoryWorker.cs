// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A registered worker.
/// </summary>
internal sealed class InMemoryWorker
{
	/// <summary>Gets how often the worker says it is there.</summary>
	internal required TimeSpan HeartbeatInterval { get; init; }

	/// <summary>Gets what the worker can run.</summary>
	internal required WorkflowDefinitionDescriptor[] Definitions { get; init; }

	/// <summary>Gets the steps the worker can run.</summary>
	internal required WorkflowStepDescriptor[] Steps { get; init; }

	/// <summary>Gets when the worker last registered.</summary>
	internal required DateTime RegisteredAt { get; init; }

	/// <summary>Gets or sets when the worker was last heard from.</summary>
	internal required DateTime LastHeartbeatAt { get; set; }
}
