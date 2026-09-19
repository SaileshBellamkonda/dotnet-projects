// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The feature health checks that packages added to a service collection, in the order they were added.
/// </summary>
/// <remarks>
/// <para>
/// The health check service learns the names of its checks when the host composes its service, before any container exists, so the names have to be readable from the service collection. The registry is found by looking for its
/// instance among the descriptors, as the feature log is (the collection is the only state a builder has), and it is written while the container is configured, on one thread; the lock only makes the snapshots consistent.
/// </para>
/// </remarks>
internal sealed class FeatureHealthCheckRegistry
{
	private readonly Lock _gate = new();

	private readonly List<FeatureHealthCheckEntry> _entries = [];

	/// <summary>Gets the entries, in the order they were added.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<FeatureHealthCheckEntry> Entries
	{
		get
		{
			lock (_gate)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Finds the registry of a service collection without creating it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The registry of <paramref name="services"/>, or <see langword="null"/> when no feature health check was added to it.</returns>
	internal static FeatureHealthCheckRegistry? Find(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(FeatureHealthCheckRegistry) && descriptor.ImplementationInstance is FeatureHealthCheckRegistry existing)
			{
				return existing;
			}
		}

		return null;
	}

	/// <summary>Finds the registry of a service collection, or creates and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The registry of <paramref name="services"/>.</returns>
	internal static FeatureHealthCheckRegistry For(IServiceCollection services)
	{
		if (Find(services) is { } existing)
		{
			return existing;
		}

		FeatureHealthCheckRegistry registry = new();
		services.AddSingleton(registry);
		return registry;
	}

	/// <summary>Adds an entry unless its name is taken.</summary>
	/// <param name="entry">The entry; the caller has checked the names.</param>
	/// <returns>What happened: the entry was added; the owner had added the name before, so nothing changed; or another owner has the name, so nothing changed.</returns>
	internal FeatureHealthCheckOutcome TryAdd(FeatureHealthCheckEntry entry)
	{
		lock (_gate)
		{
			FeatureHealthCheckEntry? taken = _entries.Find(known => string.Equals(known.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
			if (taken is null)
			{
				_entries.Add(entry);
				return FeatureHealthCheckOutcome.Added;
			}

			return string.Equals(taken.Owner, entry.Owner, StringComparison.Ordinal) ? FeatureHealthCheckOutcome.Repeated : FeatureHealthCheckOutcome.NameTaken;
		}
	}
}
