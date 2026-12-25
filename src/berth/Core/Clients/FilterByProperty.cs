// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients
{
	using System.Collections.Concurrent;
	using System.Collections.Generic;
	using GoldBull.Berth.Configurations;

	public class FilterByProperty : ConcurrentDictionary<string, IDictionary<string, bool>>
	{
		public FilterByProperty Add(string property, string value)
		{
			var values = GetOrAdd(property, _ => new Dictionary<string, bool>());
			values[value] = true;
			return this;
		}
	}

	public sealed class FilterByReuseHash : FilterByProperty
	{
		public FilterByReuseHash(IContainerConfiguration resourceConfiguration)
			: this(resourceConfiguration.GetReuseHash())
		{
		}

		public FilterByReuseHash(INetworkConfiguration resourceConfiguration)
			: this(resourceConfiguration.GetReuseHash())
		{
		}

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
