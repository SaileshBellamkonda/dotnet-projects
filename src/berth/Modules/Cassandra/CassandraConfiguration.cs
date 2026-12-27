// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Cassandra;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class CassandraConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraConfiguration" /> class.
	/// </summary>
	public CassandraConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CassandraConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CassandraConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CassandraConfiguration(CassandraConfiguration resourceConfiguration)
		: this(new CassandraConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	public CassandraConfiguration(CassandraConfiguration oldValue, CassandraConfiguration newValue)
		: base(oldValue, newValue)
	{
	}
}
