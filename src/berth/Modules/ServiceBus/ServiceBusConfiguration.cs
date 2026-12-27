// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.ServiceBus;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class ServiceBusConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusConfiguration" /> class.
	/// </summary>
	/// <param name="databaseContainer">The database container.</param>
	public ServiceBusConfiguration(IDatabaseContainer? databaseContainer = null)
	{
		DatabaseContainer = databaseContainer;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ServiceBusConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ServiceBusConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ServiceBusConfiguration(ServiceBusConfiguration resourceConfiguration)
		: this(new ServiceBusConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public ServiceBusConfiguration(ServiceBusConfiguration oldValue, ServiceBusConfiguration newValue)
		: base(oldValue, newValue)
	{
		DatabaseContainer = BuildConfiguration.Combine(oldValue.DatabaseContainer, newValue.DatabaseContainer);
	}

	/// <summary>
	/// Gets the database container.
	/// </summary>
	[JsonIgnore]
	public IDatabaseContainer? DatabaseContainer { get; }
}
