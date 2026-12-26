// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// A volume configuration.
	/// </summary>
	[PublicAPI]
	public interface IVolumeConfiguration : IResourceConfiguration<VolumesCreateParameters>
	{
		/// <summary>
		/// Gets the name.
		/// </summary>
		string Name { get; }
	}
}
