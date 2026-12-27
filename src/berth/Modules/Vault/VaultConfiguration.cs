// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Vault;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class VaultConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="VaultConfiguration" /> class.
	/// </summary>
	/// <param name="initCommands">The Vault CLI commands that run after the container has started.</param>
	public VaultConfiguration(IEnumerable<string>? initCommands = null)
	{
		InitCommands = initCommands!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public VaultConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public VaultConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public VaultConfiguration(VaultConfiguration resourceConfiguration)
		: this(new VaultConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public VaultConfiguration(VaultConfiguration oldValue, VaultConfiguration newValue)
		: base(oldValue, newValue)
	{
		InitCommands = BuildConfiguration.Combine(oldValue.InitCommands, newValue.InitCommands);
	}

	/// <summary>
	/// Gets the Vault CLI commands that run after the container has started.
	/// </summary>
	public IEnumerable<string> InitCommands { get; } = null!;
}
