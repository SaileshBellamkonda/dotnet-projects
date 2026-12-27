// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Keycloak;

/// <inheritdoc />
[PublicAPI]
public sealed class KeycloakConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakConfiguration" /> class.
	/// </summary>
	/// <param name="username">The admin username.</param>
	/// <param name="password">The admin password.</param>
	public KeycloakConfiguration(string? username = null, string? password = null)
	{
		// The builder always fills these; only a partial configuration lacks them until it is merged.
		Username = username!;
		Password = password!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public KeycloakConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public KeycloakConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public KeycloakConfiguration(KeycloakConfiguration resourceConfiguration)
		: this(new KeycloakConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KeycloakConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public KeycloakConfiguration(KeycloakConfiguration oldValue, KeycloakConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
	}

	/// <summary>
	/// Gets the admin username.
	/// </summary>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the admin password.
	/// </summary>
	public string Password { get; } = null!;
}
