// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <inheritdoc cref="ContainerConfiguration" />
	[PublicAPI]
	public sealed class SocatConfiguration : ContainerConfiguration
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="SocatConfiguration" /> class.
		/// </summary>
		/// <param name="targets">A list of target addresses.</param>
		public SocatConfiguration(
			IReadOnlyDictionary<int, string>? targets = null)
		{
			Targets = targets;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SocatConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public SocatConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SocatConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public SocatConfiguration(IContainerConfiguration resourceConfiguration)
			: base(resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SocatConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public SocatConfiguration(SocatConfiguration resourceConfiguration)
			: this(new SocatConfiguration(), resourceConfiguration)
		{
			// Passes the configuration upwards to the base implementations to create an updated immutable copy.
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SocatConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the builder calls this constructor, with its own configurations.")]
		public SocatConfiguration(SocatConfiguration oldValue, SocatConfiguration newValue)
			: base(oldValue, newValue)
		{
			Targets = BuildConfiguration.Combine(oldValue.Targets, newValue.Targets);
		}

		/// <summary>
		/// Gets a list of target addresses.
		/// </summary>
		public IReadOnlyDictionary<int, string>? Targets { get; }
	}
}
