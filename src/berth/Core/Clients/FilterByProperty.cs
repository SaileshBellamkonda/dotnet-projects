// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Collections.Concurrent;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Configurations;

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
			var values = GetOrAdd(property, _ => new Dictionary<string, bool>());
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
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public FilterByReuseHash(IContainerConfiguration resourceConfiguration)
			: this(resourceConfiguration.GetReuseHash())
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FilterByReuseHash" /> class for a network.
		/// </summary>
		/// <param name="resourceConfiguration">The network configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public FilterByReuseHash(INetworkConfiguration resourceConfiguration)
			: this(resourceConfiguration.GetReuseHash())
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="FilterByReuseHash" /> class for a volume.
		/// </summary>
		/// <param name="resourceConfiguration">The volume configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A null argument keeps failing as it did upstream; a guard would change the exception.")]
		public FilterByReuseHash(IVolumeConfiguration resourceConfiguration)
			: this(resourceConfiguration.GetReuseHash())
		{
		}

		private FilterByReuseHash(string hash)
		{
			Add("label", string.Join("=", TestcontainersClient.TestcontainersReuseHashLabel, hash));
		}
	}
}
