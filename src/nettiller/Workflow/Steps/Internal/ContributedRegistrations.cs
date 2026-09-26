// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// The checks that the registration of contributed steps and workflows makes against the engine, which the contribution registry of the core cannot make because it knows no engine.
/// </summary>
/// <remarks>
/// <para>
/// The registry of the core tells two contributing packages apart and names both when they claim one name and version. The engine keeps its catalog of workflows in the worker builder, compares a name and version by ordinal comparison,
/// refuses a repeat when the worker is built, and offers the builder no way to read what it holds, so the checks here cover what the registry cannot see: a class that the engine would not run under the name that it declares, a class that is
/// named twice in one call, and the operation that a step is metered under.
/// </para>
/// </remarks>
internal static class ContributedRegistrations
{
	private const string NOT_A_WORKFLOW = "The type is not a workflow: it does not derive from WorkflowDefinition.";

	private const string NOT_CONCRETE = "The workflow type must be a concrete class.";

	private const string NO_OWN_ATTRIBUTE = "The workflow type must carry its own [Workflow] attribute with a name and a version; an attribute that only a base class carries does not count.";

	private const string NO_NAME_OR_VERSION = "The [Workflow] attribute of the type must hold a name and a version.";

	/// <summary>
	/// Refuses a step whose operation is one that the built-in steps of NetTiller are metered under.
	/// </summary>
	/// <param name="stepNames">The names of the steps as their attributes declare them; they have passed the name policy.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stepNames"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A step name derives an operation of <see cref="NetTillerOperations.Catalog"/>: the step would be metered in the instruments of a built-in step, and a failure of it would read as one.</exception>
	public static void RejectBuiltInOperations(IEnumerable<string> stepNames)
	{
		ArgumentNullException.ThrowIfNull(stepNames);

		foreach (string name in stepNames)
		{
			string operation = ContributedNames.OperationFor(name);
			if (NetTillerOperations.Find(operation) is not null)
			{
				throw new InvalidOperationException($"The step '{name}' is metered as the operation '{operation}', which the built-in steps of NetTiller use. Rename it.");
			}
		}
	}

	/// <summary>
	/// Reads the name and version of a workflow class from its own attribute, and refuses a class that the engine would not run under that name.
	/// </summary>
	/// <param name="type">The class to register.</param>
	/// <returns>The name and version of the attribute that the class itself carries.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="type"/> is abstract (an interface is abstract), does not derive from <see cref="WorkflowDefinition"/>, does not carry its own <c>[Workflow]</c> attribute, or the attribute holds no name or no version.</exception>
	/// <remarks>
	/// The attribute is read without inheritance, as the registration of the ServiceNow product reads it: a class is registered under the attribute that it carries itself, and an attribute that only a base class carries does not
	/// count, so that a class derived from a class that carries one is not registered under the name of its base by accident.
	/// </remarks>
	public static (string Name, string Version) ReadWorkflow(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		if (type.IsAbstract)
		{
			throw new InvalidOperationException(NOT_CONCRETE);
		}

		if (!typeof(WorkflowDefinition).IsAssignableFrom(type))
		{
			throw new InvalidOperationException(NOT_A_WORKFLOW);
		}

		WorkflowAttribute attribute = type.GetCustomAttribute<WorkflowAttribute>(inherit: false) ?? throw new InvalidOperationException(NO_OWN_ATTRIBUTE);
		return attribute.Name is { } name && attribute.Version is { } version ? (name, version) : throw new InvalidOperationException(NO_NAME_OR_VERSION);
	}

	/// <summary>
	/// Checks the workflow classes of a call before any of them is registered, so that a call that is refused registers nothing.
	/// </summary>
	/// <param name="services">The service collection that holds the records of the registrations of the core.</param>
	/// <param name="scope">The worker builder that the workflows are registered with.</param>
	/// <param name="pack">The pack of the package.</param>
	/// <param name="owner">The package that registers.</param>
	/// <param name="entries">The classes of the call, each with the name and version of the attribute that it carries itself.</param>
	/// <returns>The classes to register, in the order of the call: those that no earlier call registered with this builder, each once.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The owner, the pack, or the name or version of a class breaks the policy of the core; the message is the one of the core.</exception>
	/// <exception cref="InvalidOperationException">Another owner holds the pack; a class clashes with the registration of an earlier call (the message names both packages); or two classes of the call claim one name and version (the message names the package twice).</exception>
	/// <remarks>
	/// <para>
	/// The checks of the core are made through its registry, with a call of the engine that stops the registration: the registry checks the arguments and the name policy, finds a clash with an earlier registration and tells a repeat from a
	/// registration that was not made, and an engine call that throws leaves its records as they were. Nothing is recorded by these calls and nothing is registered with the builder.
	/// </para>
	/// <para>
	/// A workflow that the host registered with its own call of the engine is outside what the checks see: the engine keeps no owner of a workflow and the builder cannot be read, so that clash is refused when the worker is built.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<(Type Type, string Name, string Version)> CheckWorkflows(IServiceCollection services, IWorkflowWorkerBuilder scope, string pack, string owner, IEnumerable<(Type Type, string Name, string Version)> entries)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(entries);

		List<(Type Type, string Name, string Version)> accepted = [];
		HashSet<Type> types = [];
		HashSet<(string Name, string Version)> keys = [];
		foreach ((Type type, string name, string version) in entries)
		{
			// A class that is named twice in one call is one registration, as a repeat of it in a later call is.
			if (!types.Add(type) || !WouldRegister(services, scope, pack, owner, type, name, version))
			{
				continue;
			}

			if (!keys.Add((name, version)))
			{
				throw new InvalidOperationException($"The workflow '{name}' (version '{version}') is contributed twice: by the package '{owner}' and by the package '{owner}'. Rename one of them, or register only one.");
			}

			accepted.Add((type, name, version));
		}

		return accepted;
	}

	// Whether the registry of the core would make a registration of the class: false for a repeat of one that was made. A registration that the registry refuses throws its own exception. The engine call stops the registration, so that
	// nothing is recorded, and is told from the exceptions of the registry by reference.
	private static bool WouldRegister(IServiceCollection services, IWorkflowWorkerBuilder scope, string pack, string owner, Type type, string name, string version)
	{
		InvalidOperationException stop = new("The registration stops before the engine is called.");
		try
		{
			_ = Contributions.TryRegister(services, scope, ContributionKind.Workflow, pack, owner, null, type, [(name, version)], () => throw stop);
			return false;
		}
		catch (InvalidOperationException caught) when (ReferenceEquals(caught, stop))
		{
			return true;
		}
	}
}
