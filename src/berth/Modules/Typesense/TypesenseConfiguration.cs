// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Typesense;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class TypesenseConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseConfiguration" /> class.
	/// </summary>
	public TypesenseConfiguration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public TypesenseConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public TypesenseConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public TypesenseConfiguration(TypesenseConfiguration resourceConfiguration)
		: this(new TypesenseConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	public TypesenseConfiguration(TypesenseConfiguration oldValue, TypesenseConfiguration newValue)
		: base(oldValue, newValue)
	{
	}
}
