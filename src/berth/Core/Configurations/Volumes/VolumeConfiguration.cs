// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <inheritdoc cref="IVolumeConfiguration" />
	[PublicAPI]
	internal sealed class VolumeConfiguration : ResourceConfiguration<VolumesCreateParameters>, IVolumeConfiguration
	{
		// A builder fills the members that are not nullable when it initializes, merges and validates the
		// configuration. A bare instance holds null there and is only the input of a merge.

		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeConfiguration" /> class.
		/// </summary>
		/// <param name="name">The name.</param>
		public VolumeConfiguration(
			string? name = null)
		{
			Name = name!;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public VolumeConfiguration(IResourceConfiguration<VolumesCreateParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public VolumeConfiguration(IVolumeConfiguration resourceConfiguration)
			: this(new VolumeConfiguration(), resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		public VolumeConfiguration(IVolumeConfiguration oldValue, IVolumeConfiguration newValue)
			: base(oldValue, newValue)
		{
			Name = BuildConfiguration.Combine(oldValue.Name, newValue.Name);
		}

		/// <inheritdoc />
		public string Name { get; } = null!;
	}
}
