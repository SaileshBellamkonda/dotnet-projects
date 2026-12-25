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

	/// <summary>
	/// Gets or sets the short name the catalogue shows for the step. When not set, the catalogue has no label.
	/// </summary>
	public string? Label { get; set; }

	/// <summary>
	/// Gets or sets what the step does, for the catalogue. When not set, the catalogue has no description.
	/// </summary>
	public string? Description { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the input of the step marks every connection name and every secret.
	/// </summary>
	/// <remarks>
	/// By setting it, the author states that every member of the input that names a connection has
	/// <see cref="ConnectionNameAttribute"/> and every member that holds a secret has
	/// <see cref="SecretValueAttribute"/>. A tool that calls steps on its own, such as a workflow built from a
	/// definition, calls only steps that state it.
	/// </remarks>
	public bool ConnectionsMarked { get; set; }
}
