// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Attributes;

/// <summary>
/// Marks a class or method as a step, discoverable through the attribute-driven
/// registration methods on <see cref="Builder.IWorkflowWorkerBuilder"/> (for example
/// <c>AddAnnotatedStepsFromInterface</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class StepAttribute : Attribute
{
	/// <summary>
	/// Gets or sets the step name registered with the Workflow.
	/// </summary>
	public required string Name { get; set; }

	/// <summary>
	/// Gets or sets the step version registered with the Workflow.
	/// </summary>
	public required string Version { get; set; }
}
