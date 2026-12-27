// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.CouchDb;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class CouchDbConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbConfiguration" /> class.
	/// </summary>
	/// <param name="username">The CouchDb username.</param>
	/// <param name="password">The CouchDb password.</param>
	public CouchDbConfiguration(
		string? username = null,
		string? password = null)
	{
		Username = username!;
		Password = password!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CouchDbConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CouchDbConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public CouchDbConfiguration(CouchDbConfiguration resourceConfiguration)
		: this(new CouchDbConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchDbConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public CouchDbConfiguration(CouchDbConfiguration oldValue, CouchDbConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
	}

	/// <summary>
	/// Gets the CouchDb username.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the CouchDb password.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string Password { get; } = null!;
}
