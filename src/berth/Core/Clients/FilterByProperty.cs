// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

/// <summary>
/// A filter of the engine, as the values of each of its properties.
/// </summary>
public class FilterByProperty : ConcurrentDictionary<string, IDictionary<string, bool>>
{
	/// <summary>
	/// Adds a value to a property of the filter.
	/// </summary>
	/// <param name="property">The property name.</param>
	/// <param name="value">The value.</param>
	/// <returns>This filter.</returns>
	public FilterByProperty Add(string property, string value)
	{
		IDictionary<string, bool> values = GetOrAdd(property, _ => new Dictionary<string, bool>());
		values[value] = true;
		return this;
	}
}

/// <summary>
/// A filter for the resources with the reuse hash of a configuration.
/// </summary>
public sealed class FilterByReuseHash : FilterByProperty
{
	/// <summary>
	/// Initializes a new instance of the <see cref="FilterByReuseHash" /> class for a container.
	/// </summary>
	/// <param name="resourceConfiguration">The container configuration.</param>
	public FilterByReuseHash(IContainerConfiguration resourceConfiguration)
		: this((resourceConfiguration ?? throw new ArgumentNullException(nameof(resourceConfiguration))).GetReuseHash())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FilterByReuseHash" /> class for a network.
	/// </summary>
	/// <param name="resourceConfiguration">The network configuration.</param>
	public FilterByReuseHash(INetworkConfiguration resourceConfiguration)
		: this((resourceConfiguration ?? throw new ArgumentNullException(nameof(resourceConfiguration))).GetReuseHash())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FilterByReuseHash" /> class for a volume.
	/// </summary>
	/// <param name="resourceConfiguration">The volume configuration.</param>
	public FilterByReuseHash(IVolumeConfiguration resourceConfiguration)
		: this((resourceConfiguration ?? throw new ArgumentNullException(nameof(resourceConfiguration))).GetReuseHash())
	{
	}

	private FilterByReuseHash(string hash)
	{
		Add("label", string.Join("=", BerthClient.BERTH_REUSE_HASH_LABEL, hash));
	}
}
