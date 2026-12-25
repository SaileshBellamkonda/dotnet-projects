// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Volumes;

	using JetBrains.Annotations;

	/// <summary>
	/// A fluent Docker volume builder.
	/// </summary>
	/// <example>
	///   The default configuration is equivalent to:
	///   <code>
	///   _ = new VolumeBuilder()
	///     .WithRuntime("docker")
	///     .WithLabel(DefaultLabels.Instance)
	///     .WithCleanUp(true)
	///     .Build();
	///   </code>
	/// </example>
	[PublicAPI]
	public class VolumeBuilder : AbstractBuilder<VolumeBuilder, IVolume, VolumesCreateParameters, IVolumeConfiguration>, IVolumeBuilder<VolumeBuilder>
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeBuilder" /> class.
		/// </summary>
		public VolumeBuilder()
			: this(new VolumeConfiguration())
		{
			DockerResourceConfiguration = Init().DockerResourceConfiguration;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="VolumeBuilder" /> class.
		/// </summary>
		/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
		protected VolumeBuilder(IVolumeConfiguration dockerResourceConfiguration)
			: base(dockerResourceConfiguration)
		{
			DockerResourceConfiguration = dockerResourceConfiguration;
		}

		/// <inheritdoc />
		protected override IVolumeConfiguration DockerResourceConfiguration { get; }

		/// <inheritdoc />
		public VolumeBuilder WithName(string name)
		{
			return Merge(DockerResourceConfiguration, new VolumeConfiguration(name: name));
		}

		/// <inheritdoc />
		public override IVolume Build()
		{
			Validate();
			return new DockerVolume(DockerResourceConfiguration);
		}

		/// <inheritdoc />
		protected sealed override VolumeBuilder Init()
		{
			return base.Init().WithName(Guid.NewGuid().ToString("D"));
		}

		/// <inheritdoc />
		protected override void Validate()
		{
			base.Validate();

			_ = Guard.Argument(DockerResourceConfiguration.Name, nameof(DockerResourceConfiguration.Name))
				.NotNull()
				.NotEmpty();
		}

		/// <inheritdoc />
		protected override VolumeBuilder Clone(IResourceConfiguration<VolumesCreateParameters> resourceConfiguration)
		{
			return Merge(DockerResourceConfiguration, new VolumeConfiguration(resourceConfiguration));
		}

		/// <inheritdoc />
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the base builder calls this override, with its own configurations.")]
		protected override VolumeBuilder Merge(IVolumeConfiguration oldValue, IVolumeConfiguration newValue)
		{
			return new VolumeBuilder(new VolumeConfiguration(oldValue, newValue));
		}
	}
}
