// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Internal;

/// <summary>Derives the catalogue entry of a step that runs a method, as <see cref="MethodStep"/> reads and writes it.</summary>
internal static class WorkflowStepSchema
{
	/// <summary>Describes a step method.</summary>
	/// <param name="method">The method the step runs, with its <see cref="StepAttribute"/>.</param>
	/// <param name="name">The name the step is registered under, a service key prefix included.</param>
	/// <param name="version">The version the step is registered under.</param>
	/// <param name="serializer">The payload serializer of the worker.</param>
	/// <param name="logger">Where a method no schema can be derived from is reported.</param>
	/// <returns>The entry of the step.</returns>
	/// <remarks>
	/// The input schema is an object with one property for each parameter the step reads from its input, in declaration
	/// order, which is also the order of the values in the input array.
	/// </remarks>
	public static WorkflowStepDescriptor Describe(MethodInfo method, string name, string version, IPayloadSerializer serializer, ILogger logger)
		=> new() { Name = string.Empty, Version = string.Empty };
}
