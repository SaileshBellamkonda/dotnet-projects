// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Extension methods for registering a <see cref="WorkflowDefinition"/> type decorated with
/// <see cref="WorkflowAttribute"/> onto an <see cref="IWorkflowWorkerBuilder"/>.
/// </summary>
public static class WorkflowWorkerBuilderExtensions
{
	/// <summary>
	/// Registers <paramref name="workflowType"/> as a workflow, using the name/version from its
	/// <see cref="WorkflowAttribute"/>.
	/// </summary>
	/// <param name="builder">The builder to configure.</param>
	/// <param name="workflowType">A concrete <see cref="WorkflowDefinition"/> type decorated with <see cref="WorkflowAttribute"/>.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="workflowType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="workflowType"/> is not decorated with <see cref="WorkflowAttribute"/>, or does not derive from <see cref="WorkflowDefinition"/>.</exception>
	public static IWorkflowWorkerBuilder AddAnnotatedWorkflowsFrom(this IWorkflowWorkerBuilder builder, Type workflowType)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(workflowType);

		WorkflowAttribute typeAttribute = workflowType.GetCustomAttribute<WorkflowAttribute>()
			?? throw new ArgumentException(
				$"Type '{workflowType}' is not decorated with [{nameof(WorkflowAttribute)}].",
				nameof(workflowType));

		// Checked here rather than left to the cast below, so a type that is annotated but does not derive from
		// WorkflowDefinition is reported against the registration that named it instead of failing at first
		// dispatch, by which time the connection to this call is gone.
		if (!typeof(WorkflowDefinition).IsAssignableFrom(workflowType))
		{
			throw new ArgumentException(
				$"Type '{workflowType}' is decorated with [{nameof(WorkflowAttribute)}] but does not derive from {nameof(WorkflowDefinition)}.",
				nameof(workflowType));
		}

		IWorkflowWorkerBuilder registered = builder.AddWorkflow(
			provider => (WorkflowDefinition)ActivatorUtilities.GetServiceOrCreateInstance(provider, workflowType),
			typeAttribute.Name,
			typeAttribute.Version);

		// Remembered so that the input schema can be derived once the payload serializer is known.
		if (builder is WorkflowWorkerBuilder annotated && FindInputType(workflowType) is { } inputType)
		{
			annotated.RecordWorkflowInput(typeAttribute.Name, typeAttribute.Version, inputType);
		}

		return registered;
	}

	/// <summary>Finds the input type of a workflow built on <see cref="WorkflowBase{TInput, TResult}"/>.</summary>
	/// <returns>The type, or <see langword="null"/> for a workflow that reads its input itself.</returns>
	private static Type? FindInputType(Type workflowType)
	{
		for (Type? type = workflowType.BaseType; type is not null; type = type.BaseType)
		{
			if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(WorkflowBase<,>))
			{
				return type.GetGenericArguments()[0];
			}
		}

		return null;
	}
}
