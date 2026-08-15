// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A name+version keyed catalog of <see cref="InstanceFactory{T}"/> registrations, resolved at dispatch time.
/// </summary>
/// <remarks>
/// Exact name+version lookup only, no "exactly one version registered under a name" fallback matching,
/// no <c>FrozenDictionary</c> optimization — a duplicate registration or an unresolvable lookup always throws
/// rather than silently picking a default. Built generically so it serves both
/// <c>WorkflowDefinition</c> and <c>StepDefinition</c>.
/// </remarks>
/// <typeparam name="T">The type this catalog resolves instances of.</typeparam>
public sealed class RegisteredInstanceCatalog<T>
{
	private readonly Dictionary<(string Name, string Version), InstanceFactory<T>> _factories = [];

	/// <summary>Registers a factory under its own <see cref="InstanceFactory{T}.Name"/>/<see cref="InstanceFactory{T}.Version"/>.</summary>
	/// <param name="factory">The factory to register.</param>
	/// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A factory with the same name and version is already registered.</exception>
	public void Add(InstanceFactory<T> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);

		(string Name, string Version) key = (factory.Name, factory.Version ?? string.Empty);
		if (!_factories.TryAdd(key, factory))
		{
			throw new InvalidOperationException(
				$"A {typeof(T).Name} named '{factory.Name}' (version '{factory.Version}') is already registered.");
		}
	}

	/// <summary>Attempts to resolve the factory registered under an exact name and version.</summary>
	/// <param name="name">The registered name to look up.</param>
	/// <param name="version">The registered version to look up, or <see langword="null"/> for an unversioned registration.</param>
	/// <param name="factory">The resolved factory, if found.</param>
	/// <returns><see langword="true"/> if a matching factory is registered; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public bool TryGet(string name, string? version, [NotNullWhen(true)] out InstanceFactory<T>? factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return _factories.TryGetValue((name, version ?? string.Empty), out factory);
	}

	/// <summary>Resolves the factory registered under an exact name and version and creates a new instance.</summary>
	/// <param name="name">The registered name to look up.</param>
	/// <param name="version">The registered version to look up, or <see langword="null"/> for an unversioned registration.</param>
	/// <param name="serviceProvider">The service provider to create the instance with, or <see langword="null"/> for non-DI creation.</param>
	/// <returns>The newly-created instance.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="KeyNotFoundException">No factory is registered under <paramref name="name"/> and <paramref name="version"/>.</exception>
	public T CreateInstance(string name, string? version, IServiceProvider? serviceProvider)
		=> TryGet(name, version, out InstanceFactory<T>? factory)
			? factory.Create(serviceProvider)
			: throw new KeyNotFoundException($"No {typeof(T).Name} named '{name}' (version '{version}') is registered.");

	/// <summary>Gets the distinct names registered in this catalog, across every version.</summary>
	/// <remarks>
	/// A registration-time snapshot, not a live view — callers such as <see cref="WorkflowWorker"/>'s introspection
	/// properties take it once after <c>StartAsync</c> closes the catalog, since <see cref="Add"/> can no longer
	/// run past that point anyway.
	/// </remarks>
	public IReadOnlyCollection<string> Names => [.. _factories.Keys.Select(static key => key.Name).Distinct(StringComparer.Ordinal)];

	/// <summary>Gets every registered name and version, the version empty for an unversioned registration.</summary>
	/// <remarks>A snapshot, like <see cref="Names"/>; ordered by name and then version.</remarks>
	internal IReadOnlyList<(string Name, string Version)> Keys
		=> [.. _factories.Keys.OrderBy(static key => key.Name, StringComparer.Ordinal).ThenBy(static key => key.Version, StringComparer.Ordinal)];
}
