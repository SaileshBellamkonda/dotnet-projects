// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// The configuration of a compose project.
	/// </summary>
	[PublicAPI]
	public sealed class ComposeConfiguration : ResourceConfiguration<CreateContainerParameters>
	{
		// A builder fills the members that are not nullable when it initializes, merges and validates the
		// configuration. A bare instance holds null there and is only the input of a merge.

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeConfiguration" /> class.
		/// </summary>
		/// <param name="composeFiles">The compose files.</param>
		/// <param name="projectName">The project name.</param>
		/// <param name="projectNamePrefix">The project name prefix.</param>
		/// <param name="services">The services to start.</param>
		/// <param name="scaledServices">The services and the number of containers they run.</param>
		/// <param name="exposedServices">The service ports the test host reaches.</param>
		/// <param name="serviceReadiness">What tells that a service is ready.</param>
		/// <param name="environment">The variables for the substitution in the compose files.</param>
		public ComposeConfiguration(
			IEnumerable<string>? composeFiles = null,
			string? projectName = null,
			string? projectNamePrefix = null,
			IEnumerable<string>? services = null,
			IReadOnlyDictionary<string, ushort>? scaledServices = null,
			IEnumerable<ComposeExposedService>? exposedServices = null,
			IEnumerable<ComposeServiceReadiness>? serviceReadiness = null,
			IReadOnlyDictionary<string, string>? environment = null)
		{
			ComposeFiles = composeFiles!;
			ProjectName = projectName!;
			ProjectNamePrefix = projectNamePrefix;
			Services = services!;
			ScaledServices = scaledServices!;
			ExposedServices = exposedServices!;
			ServiceReadiness = serviceReadiness!;
			Environment = environment!;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The resource configuration.</param>
		public ComposeConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The resource configuration.</param>
		public ComposeConfiguration(ComposeConfiguration resourceConfiguration)
			: this(new ComposeConfiguration(), resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old resource configuration.</param>
		/// <param name="newValue">The new resource configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the builder calls this, with its own configurations.")]
		public ComposeConfiguration(ComposeConfiguration oldValue, ComposeConfiguration newValue)
			: base(oldValue, newValue)
		{
			ComposeFiles = BuildConfiguration.Combine(oldValue.ComposeFiles, newValue.ComposeFiles);
			ProjectName = BuildConfiguration.Combine(oldValue.ProjectName, newValue.ProjectName);
			ProjectNamePrefix = BuildConfiguration.Combine(oldValue.ProjectNamePrefix, newValue.ProjectNamePrefix);
			Services = BuildConfiguration.Combine(oldValue.Services, newValue.Services);
			ScaledServices = BuildConfiguration.Combine(oldValue.ScaledServices, newValue.ScaledServices);
			ExposedServices = BuildConfiguration.Combine(oldValue.ExposedServices, newValue.ExposedServices);
			ServiceReadiness = BuildConfiguration.Combine(oldValue.ServiceReadiness, newValue.ServiceReadiness);
			Environment = BuildConfiguration.Combine(oldValue.Environment, newValue.Environment);
		}

		/// <summary>
		/// Gets the compose files.
		/// </summary>
		public IEnumerable<string> ComposeFiles { get; } = null!;

		/// <summary>
		/// Gets the project name.
		/// </summary>
		public string ProjectName { get; } = null!;

		/// <summary>
		/// Gets the project name prefix.
		/// </summary>
		public string? ProjectNamePrefix { get; }

		/// <summary>
		/// Gets the services to start; empty means every service.
		/// </summary>
		public IEnumerable<string> Services { get; } = null!;

		/// <summary>
		/// Gets the services and the number of containers they run.
		/// </summary>
		public IReadOnlyDictionary<string, ushort> ScaledServices { get; } = null!;

		/// <summary>
		/// Gets the service ports the test host reaches.
		/// </summary>
		public IEnumerable<ComposeExposedService> ExposedServices { get; } = null!;

		/// <summary>
		/// Gets what tells that a service is ready.
		/// </summary>
		public IEnumerable<ComposeServiceReadiness> ServiceReadiness { get; } = null!;

		/// <summary>
		/// Gets the variables for the substitution in the compose files.
		/// </summary>
		public IReadOnlyDictionary<string, string> Environment { get; } = null!;
	}
}
