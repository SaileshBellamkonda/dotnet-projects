// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Collections.Generic;
	using System.Text.Json.Serialization;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <inheritdoc cref="INetworkConfiguration" />
	[PublicAPI]
	internal sealed class NetworkConfiguration : ResourceConfiguration<NetworksCreateParameters>, INetworkConfiguration
	{
		// A builder fills the members that are not nullable when it initializes, merges and validates the
		// configuration. A bare instance holds null there and is only the input of a merge.

		/// <summary>
		/// Initializes a new instance of the <see cref="NetworkConfiguration" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="driver">The driver.</param>
		/// <param name="options">A dictionary of network options.</param>
		public NetworkConfiguration(
			string? name = null,
			NetworkDriver driver = default,
			IReadOnlyDictionary<string, string>? options = null)
		{
			Name = name!;
			Driver = driver;
			Options = options!;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="NetworkConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public NetworkConfiguration(IResourceConfiguration<NetworksCreateParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="NetworkConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public NetworkConfiguration(INetworkConfiguration resourceConfiguration)
			: this(new NetworkConfiguration(), resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="NetworkConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		public NetworkConfiguration(INetworkConfiguration oldValue, INetworkConfiguration newValue)
			: base(oldValue, newValue)
		{
			Name = BuildConfiguration.Combine(oldValue.Name, newValue.Name);
			Driver = BuildConfiguration.Combine(oldValue.Driver, newValue.Driver);
			Options = BuildConfiguration.Combine(oldValue.Options, newValue.Options);
		}

		/// <inheritdoc />
		public string Name { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public NetworkDriver Driver { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public IReadOnlyDictionary<string, string> Options { get; } = null!;
	}
}
