// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Binds a registered name (and optional version) to a factory that creates instances of <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// Deliberately a sealed, delegate-backed wrapper rather than an abstract base with an overridable <c>Create</c>
/// method: nothing in this repo subclasses per-registration behavior, and every other extensibility hook in this
/// engine (<see cref="WorkItemPump{T}"/>'s <c>ReleaseWorkItem</c>/<c>AbandonWorkItem</c>, and elsewhere) is
/// already delegate-shaped, so this follows the same convention. <c>create</c> accepts an
/// <see cref="IServiceProvider"/> so a caller (the dispatchers) can resolve DI-scoped instances.
/// </remarks>
/// <typeparam name="T">The type this factory creates instances of.</typeparam>
public sealed class InstanceFactory<T>
{
	private readonly Func<IServiceProvider?, T> _create;

	/// <summary>Initializes a new instance of the <see cref="InstanceFactory{T}"/> class.</summary>
	/// <param name="name">The registered name this factory creates instances for.</param>
	/// <param name="version">The registered version this factory creates instances for, or <see langword="null"/> for an unversioned registration.</param>
	/// <param name="create">Creates a new instance, given the caller's (possibly <see langword="null"/>) service provider.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="create"/> is <see langword="null"/>.</exception>
	public InstanceFactory(string name, string? version, Func<IServiceProvider?, T> create)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(create);

		Name = name;
		Version = version;
		this._create = create;
	}

	/// <summary>Gets the registered name this factory creates instances for.</summary>
	public string Name { get; }

	/// <summary>Gets the registered version this factory creates instances for, or <see langword="null"/> for an unversioned registration.</summary>
	public string? Version { get; }

	/// <summary>Creates a new instance.</summary>
	/// <param name="serviceProvider">The service provider to create the instance with, or <see langword="null"/> for non-DI creation.</param>
	/// <returns>The newly-created instance.</returns>
	public T Create(IServiceProvider? serviceProvider) => _create(serviceProvider);
}
