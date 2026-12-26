// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Collections.Generic;

	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// A network configuration.
	/// </summary>
	[PublicAPI]
	public interface INetworkConfiguration : IResourceConfiguration<NetworksCreateParameters>
	{
		/// <summary>
		/// Gets the name.
		/// </summary>
		string Name { get; }

		/// <summary>
		/// Gets the driver.
		/// </summary>
		NetworkDriver Driver { get; }

		/// <summary>
		/// Gets a dictionary of network options.
		/// </summary>
		IReadOnlyDictionary<string, string> Options { get; }
	}
}
