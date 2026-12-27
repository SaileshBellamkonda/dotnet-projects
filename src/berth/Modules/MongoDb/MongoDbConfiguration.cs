// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.MongoDb;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class MongoDbConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbConfiguration" /> class.
	/// </summary>
	/// <param name="username">The MongoDb username.</param>
	/// <param name="password">The MongoDb password.</param>
	/// <param name="replicaSetName">The replica set name.</param>
	public MongoDbConfiguration(
		string? username = null,
		string? password = null,
		string? replicaSetName = null)
	{
		Username = username!;
		Password = password!;
		ReplicaSetName = replicaSetName;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbConfiguration(MongoDbConfiguration resourceConfiguration)
		: this(new MongoDbConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public MongoDbConfiguration(MongoDbConfiguration oldValue, MongoDbConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
		ReplicaSetName = BuildConfiguration.Combine(oldValue.ReplicaSetName, newValue.ReplicaSetName);
	}

	/// <summary>
	/// Gets the MongoDb username.
	/// </summary>
	/// <value>The username; a built configuration has one, which may be empty.</value>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the MongoDb password.
	/// </summary>
	/// <value>The password; a built configuration has one, which may be empty.</value>
	public string Password { get; } = null!;

	/// <summary>
	/// Gets the replica set name.
	/// </summary>
	/// <remarks>
	/// If specified, the container will be started as a single-node replica set.
	/// </remarks>
	/// <value>The name, or <see langword="null" /> for a single server.</value>
	public string? ReplicaSetName { get; }
}
