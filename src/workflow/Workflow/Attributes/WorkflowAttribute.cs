// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Attributes;

/// <summary>
/// Marks a class or method as a workflow, discoverable through the attribute-driven
/// registration methods on <see cref="Builder.IWorkflowWorkerBuilder"/> (for example
/// <c>AddAnnotatedWorkflowsFrom</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class WorkflowAttribute : Attribute
{
	/// <summary>
	/// Gets or sets the workflow name registered with the Workflow.
	/// </summary>
	public required string Name { get; set; }

	/// <summary>
	/// Gets or sets the workflow version registered with the Workflow.
	/// </summary>
	public required string Version { get; set; }

	/// <summary>
	/// Gets or sets the short name the catalogue shows for the workflow. When not set, the catalogue has no label.
	/// </summary>
	public string? Label { get; set; }

	/// <summary>
	/// Gets or sets what the workflow does, for the catalogue. When not set, the catalogue has no description.
	/// </summary>
	public string? Description { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the input of the workflow marks every connection name and every secret.
	/// </summary>
	/// <remarks>
	/// By setting it, the author states that every member of the input that names a connection has
	/// <see cref="ConnectionNameAttribute"/> and every member that holds a secret has
	/// <see cref="SecretValueAttribute"/>. A tool that starts workflows on its own, such as a workflow built from a
	/// definition, calls only workflows that state it.
	/// </remarks>
	public bool ConnectionsMarked { get; set; }
}
