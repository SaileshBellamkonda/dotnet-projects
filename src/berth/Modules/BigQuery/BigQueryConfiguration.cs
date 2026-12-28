// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.BigQuery;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class BigQueryConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryConfiguration" /> class.
	/// </summary>
	public BigQueryConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public BigQueryConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public BigQueryConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public BigQueryConfiguration(BigQueryConfiguration resourceConfiguration)
		: this(new BigQueryConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	public BigQueryConfiguration(BigQueryConfiguration oldValue, BigQueryConfiguration newValue)
		: base(oldValue, newValue)
	{
	}
}
