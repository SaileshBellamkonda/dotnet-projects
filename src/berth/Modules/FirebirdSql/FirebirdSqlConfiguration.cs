// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.FirebirdSql;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class FirebirdSqlConfiguration : ContainerConfiguration
{
	private readonly string _database = null!;

	/// <summary>
	/// Initializes a new instance of the <see cref="FirebirdSqlConfiguration" /> class.
	/// </summary>
	/// <param name="database">The FirebirdSql database.</param>
	/// <param name="username">The FirebirdSql username.</param>
	/// <param name="password">The FirebirdSql password.</param>
	public FirebirdSqlConfiguration(
		string? database = null,
		string? username = null,
		string? password = null)
	{
		// The builder always fills these; only a partial configuration lacks them until it is merged.
		_database = database!;
		Username = username!;
		Password = password!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirebirdSqlConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public FirebirdSqlConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirebirdSqlConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public FirebirdSqlConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirebirdSqlConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public FirebirdSqlConfiguration(FirebirdSqlConfiguration resourceConfiguration)
		: this(new FirebirdSqlConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirebirdSqlConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public FirebirdSqlConfiguration(FirebirdSqlConfiguration oldValue, FirebirdSqlConfiguration newValue)
		: base(oldValue, newValue)
	{
		_database = BuildConfiguration.Combine(oldValue._database, newValue._database);
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
	}

	/// <summary>
	/// Gets the FirebirdSql database.
	/// </summary>
	public string Database => Image.Tag != null && (Image.Tag.StartsWith("2.5", StringComparison.Ordinal) || Image.Tag.StartsWith("v2.5", StringComparison.Ordinal)) ? string.Join("/", "/firebird/data", _database) : _database;

	/// <summary>
	/// Gets the FirebirdSql username.
	/// </summary>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the FirebirdSql password.
	/// </summary>
	public string Password { get; } = null!;
}
