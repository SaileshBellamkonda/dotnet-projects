// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.ContainerRuntimes;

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
