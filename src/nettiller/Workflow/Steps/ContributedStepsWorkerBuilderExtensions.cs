// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Steps.Internal;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Extension methods that let a package contribute steps of its own to the workflow engine's worker builder, once, and without clashing with the steps of another package.
/// </summary>
/// <remarks>
/// <para>
/// A package that adds steps to NetTiller registers them with <see cref="AddContributedSteps{TSteps}"/> instead of calling the engine directly. The call reads the <c>[Step]</c> attributes of the contract, checks the names against
/// the name policy of <see cref="ContributedNames"/> and against everything the other packages contributed to the same worker builder, and only then registers the steps with the engine and the implementation with the container.
/// A repeat of the same registration does nothing, and a clash is found when the package is registered, at start-up, and not when the worker is built. The message names both packages; when the other side is a step that the host registered with its own
/// <c>AddStep</c> call, which names no package, the engine's message says that a registration named no package.
/// </para>
/// <para>
/// The steps are created from a <see cref="DeviceStepContext"/>: the client of their credential domain and a <see cref="DeviceStepRunner"/> that runs a body under the deadline, the failure mapping and the scrubbing that NetTiller applies to its own steps.
/// </para>
/// <para>
/// The registration is bound to the worker builder it is made on: the builders of two workers (two service keys of <c>AddWorkflowWorker</c>) are two scopes, and a package registers its steps once in each.
/// </para>
/// </remarks>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="Contributions"/>
public static class ContributedStepsWorkerBuilderExtensions
{
	private const string NOT_AN_INTERFACE = "The contract of the steps must be an interface.";

	private const string NO_STEPS = "The contract of the steps must declare at least one method with a [Step] attribute.";

	/// <summary>
	/// Registers the steps that a package declares on an interface with the workflow worker builder and the implementation of the interface with the container, once.
	/// </summary>
	/// <typeparam name="TSteps">The interface that declares the steps: each public method with a <c>[Step]</c> attribute is one step, named as the attribute names it, under <paramref name="serviceKey"/> when one is given.</typeparam>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="pack">The pack of the package: the first segment of the name of every step, see <see cref="ContributedNames"/>.</param>
	/// <param name="owner">The owner of the package: a constant, the full name of its assembly, which the message of a clash shows.</param>
	/// <param name="serviceKey">The service key of the credential domain the steps are registered for, or <see langword="null"/> for the default domain. It prefixes the runtime name of each step, and the implementation is registered under it.</param>
	/// <param name="create">Creates the implementation of <typeparamref name="TSteps"/> from the context of one resolution. It is called each time the container resolves <typeparamref name="TSteps"/> for the key, and must not keep the context. It is registered with the container as a transient service, under <paramref name="serviceKey"/> when one is given, and a registration of the host for the same service wins.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="pack"/>, <paramref name="owner"/> or <paramref name="create"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><typeparamref name="TSteps"/> is not an interface or declares no step; or the name policy refuses the pack, the owner, the service key or a step name (see <see cref="Contributions.TryRegister"/>). The messages are fixed text.</exception>
	/// <exception cref="InvalidOperationException">Another package contributed the same step name and version to this builder, or another package holds the pack (the message names both packages); another registration of the same name and version reached the builder first, whether a package made it or the host's own <c>AddStep</c> call (the engine's message names the package, and says that a registration named no package for the host's call); two names derive one telemetry operation; or a step derives an operation of a built-in step.</exception>
	/// <remarks>
	/// <para>
	/// The call is idempotent for one builder, pack, service key and interface: the second call returns the builder and calls neither the engine nor the container. A call that is refused (the name policy, a clash with another package) registers nothing with
	/// the container and records nothing, so the same call can be made again after the cause is fixed. The refusal of a step that another registration already holds can come from the engine part way through the interface, after the
	/// steps before it were registered; a registration error aborts start-up, so that case is not recoverable in the same process.
	/// </para>
	/// <para>
	/// The method registers what the steps share (the options, their validator and the telemetry, with <c>TryAdd</c>, binding nothing). A host binds the options of the credential domain itself:
	/// <c>services.AddOptions&lt;NetTillerStepOptions&gt;(key).BindConfiguration("&lt;section&gt;:Steps")</c>. The steps are created through <paramref name="create"/> and so see the options at the time they are resolved,
	/// but the defaults apply until the host binds them, among them <see cref="NetTillerStepOptions.AllowRequestConnectionOverride"/> set to <see langword="false"/>.
	/// </para>
	/// <para>
	/// The credential domain must be registered with <c>AddNetTiller</c> for the same key: <see cref="DeviceStepContext.Client"/> is the client registered for it. A package whose verb calls this method calls <c>AddNetTiller</c> first.
	/// </para>
	/// <para>
	/// The steps run with the deadline, the failure mapping and the scrubbing of NetTiller only when their bodies go through <see cref="DeviceStepRunner.RunAsync"/>; the method itself adds none of them around the steps.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddContributedSteps<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TSteps>(
		this IWorkflowWorkerBuilder builder,
		string pack,
		string owner,
		string? serviceKey,
		Func<DeviceStepContext, TSteps> create)
		where TSteps : class
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(pack);
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(create);

		Type contract = typeof(TSteps);
		if (!contract.IsInterface)
		{
			throw new ArgumentException(NOT_AN_INTERFACE);
		}

		// The names are read here, from the same attributes and the same methods the engine reads, so no list of names can drift from the contract.
		List<(string Name, string Version)> names = [];
		foreach (MethodInfo method in contract.GetMethods())
		{
			if (method.GetCustomAttribute<StepAttribute>() is { } step)
			{
				names.Add((step.Name, step.Version));
			}
		}

		if (names.Count == 0)
		{
			throw new ArgumentException(NO_STEPS);
		}

		string[] stepNames = [.. names.Select(static entry => entry.Name)];

		// The scope is the builder itself, never the wrapper: the engine keeps its catalog in the builder, and the scope is compared by reference. The container is written last, after the engine accepted the steps, so a refusal leaves no descriptor.
		_ = Contributions.TryRegister(builder.Services, builder, ContributionKind.Step, pack, owner, serviceKey, contract, names, () =>
		{
			ContributedRegistrations.RejectBuiltInOperations(stepNames);

			_ = new OwnerWorkerBuilder(builder, owner).AddAnnotatedStepsFromInterface<TSteps>(serviceKey);
			NetTillerStepRegistration.AddSharedStepServices(builder.Services);
			AddImplementation(builder.Services, serviceKey, stepNames, create);
		});

		return builder;
	}

	private static void AddImplementation<TSteps>(IServiceCollection services, string? serviceKey, string[] stepNames, Func<DeviceStepContext, TSteps> create)
		where TSteps : class
	{
		if (serviceKey is null)
		{
			services.TryAddTransient(provider => create(NetTillerStepRegistration.CreateDeviceContext(provider, null, stepNames)));
		}
		else
		{
			services.TryAddKeyedTransient(serviceKey, (provider, key) => create(NetTillerStepRegistration.CreateDeviceContext(provider, (string)key!, stepNames)));
		}
	}

	/// <summary>
	/// A worker builder that registers on behalf of an owner: it forwards every call to the builder it wraps, and passes the owner with every step, so that a clash is reported at the registration with the package named.
	/// </summary>
	/// <remarks>
	/// The engine registers the steps of an interface through the overload of <c>AddStep</c> that takes no owner, and offers no way to pass one; this wrapper is the one place that adds it.
	/// </remarks>
	/// <param name="inner">The builder that receives the registrations.</param>
	/// <param name="owner">The owner of the package that registers.</param>
	internal sealed class OwnerWorkerBuilder(IWorkflowWorkerBuilder inner, string owner) : IWorkflowWorkerBuilder
	{
		/// <inheritdoc/>
		public IServiceCollection Services => inner.Services;

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
		{
			_ = inner.AddWorkflow(factory, name, version);
			return this;
		}

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
		{
			_ = inner.AddStep(factory, name, version, owner);
			return this;
		}

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name)
		{
			_ = inner.AddEntity(factory, name);
			return this;
		}

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
		{
			_ = inner.AddWorkflowDispatcherMiddleware(middleware);
			return this;
		}

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
		{
			_ = inner.AddStepDispatcherMiddleware(middleware);
			return this;
		}

		/// <inheritdoc/>
		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
		{
			_ = inner.AddEntityDispatcherMiddleware(middleware);
			return this;
		}
	}
}
