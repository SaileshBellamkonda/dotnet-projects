// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Attributes;

/// <summary>
/// Marks a class as a durable entity, discoverable through the attribute-driven registration methods on
/// <see cref="Builder.IWorkflowWorkerBuilder"/>.
/// </summary>
/// <remarks>
/// <strong>Named, and deliberately not versioned</strong> — unlike <see cref="WorkflowAttribute"/> and
/// <see cref="StepAttribute"/>. An entity's name is half of its address (<c>@name@key</c>); its key is the
/// other half and belongs to the caller, not the registration, so a version here would be a field that looks
/// like the other two and is not.
/// <para>
/// The name is required rather than defaulted to the CLR type name: an
/// entity's wire name outlives the class that implements it, and a convenience default silently turns a rename
/// or a namespace move into an addressing change no compiler can catch.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
public sealed class EntityAttribute : Attribute
{
	/// <summary>
	/// Gets or sets the entity name registered with the worker — the <c>name</c> of <c>@name@key</c>.
	/// </summary>
	public required string Name { get; set; }
}
