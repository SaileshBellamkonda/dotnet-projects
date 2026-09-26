// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Steps.Internal;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Extension methods that let a package contribute workflows of its own to the workflow engine's worker builder, once, and without clashing with the workflows of another package.
/// </summary>
/// <remarks>
/// <para>
/// A package that adds workflows to NetTiller registers them with <see cref="AddContributedWorkflows"/> instead of calling <c>AddAnnotatedWorkflowsFrom</c> of the engine. The call reads the <c>[Workflow]</c> attribute that each class carries itself,
/// checks the names against the name policy of <see cref="ContributedNames"/> and against everything the other packages contributed to the same worker builder, and only then registers the workflows with the engine. A repeat of the
/// same registration does nothing, and a clash with another package is found when the package is registered, at start-up, and not when the worker is built. The message names both packages.
/// </para>
/// <para>
/// The registration is bound to the worker builder it is made on: the builders of two workers (two service keys of <c>AddWorkflowWorker</c>) are two scopes, and a package registers its workflows once in each. A workflow is registered under its
/// name, without a service key: it reaches the devices through the steps of the credential domain that it names in its requests.
/// </para>
/// <para>
/// <b>Limits.</b> The method is a guard rail and not a sandbox: it does not stop a package from registering through the engine's own methods. The engine records no owner of a workflow and the worker builder cannot be read, so a workflow that
/// the host registered with its own call, or a built-in workflow, is not seen: such a clash is refused by the engine when the worker is built, with a message that names no package.
/// </para>
/// </remarks>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="Contributions"/>
public static class ContributedWorkflowsWorkerBuilderExtensions
{
	/// <summary>
	/// Registers workflow classes that a package contributes.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="pack">The pack of the package: letters and digits that start with a letter, which no first-party work reserves. The name of every workflow starts with it and a slash.</param>
	/// <param name="owner">The owner of the package: a constant, the full name of its assembly (never read from the type), in the name grammar of the feature model.</param>
	/// <param name="workflowTypes">The workflow classes. Each must be concrete, derive from <c>WorkflowDefinition</c> and carry its own <c>[Workflow]</c> attribute with a name and a version; an attribute that only a base class carries does not count.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="pack"/>, <paramref name="owner"/> or <paramref name="workflowTypes"/> is <see langword="null"/>, or one of the types is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="workflowTypes"/> is empty; <paramref name="owner"/> is not in the name grammar; <paramref name="pack"/> is malformed or reserved; or the name or version of a workflow breaks the name policy. The messages are fixed text.</exception>
	/// <exception cref="InvalidOperationException">
	/// A type is abstract, does not derive from <c>WorkflowDefinition</c> or has no <c>[Workflow]</c> attribute of its own (an attribute that only a base class carries does not count); another owner holds the pack; or the name and version of
	/// a workflow is already registered by the same or another contributing package, or by another class of the call (the message names both packages).
	/// </exception>
	/// <remarks>
	/// <para>
	/// Every class is checked before any is registered: its attribute, the name policy, a clash with the registration of an earlier call, and a clash between two classes of the call. A call that is refused for one of these registers nothing and
	/// records nothing, whichever class of the call is the one that is refused. A class is registered once for each worker builder: a second call for the class, and a class that is named twice in one call, register it once.
	/// </para>
	/// <para>
	/// What the checks do not cover is the host's own registrations and the other callers of the builder: a workflow of the same name and version that was registered with the engine's own methods is refused when the worker is built, naming no package.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddContributedWorkflows(this IWorkflowWorkerBuilder builder, string pack, string owner, params IReadOnlyList<Type> workflowTypes)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(workflowTypes);

		if (workflowTypes.Count == 0)
		{
			throw new ArgumentException("At least one workflow class is required.", nameof(workflowTypes));
		}

		List<(Type Type, string Name, string Version)> entries = [];
		foreach (Type type in workflowTypes)
		{
			ArgumentNullException.ThrowIfNull(type, nameof(workflowTypes));

			(string name, string version) = ContributedRegistrations.ReadWorkflow(type);
			entries.Add((type, name, version));
		}

		// The scope is the builder itself, as for the steps: the engine keeps its catalog in the builder, and the scope is compared by reference.
		foreach ((Type type, string name, string version) in ContributedRegistrations.CheckWorkflows(builder.Services, builder, pack, owner, entries))
		{
			_ = Contributions.TryRegister(
				builder.Services,
				builder,
				ContributionKind.Workflow,
				pack,
				owner,
				null,
				type,
				[(name, version)],
				() =>
				{
					_ = builder.AddAnnotatedWorkflowsFrom(type);
				});
		}

		return builder;
	}
}
