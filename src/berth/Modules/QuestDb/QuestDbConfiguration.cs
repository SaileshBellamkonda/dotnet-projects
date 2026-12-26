// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.QuestDb;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class QuestDbConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbConfiguration" /> class.
	/// </summary>
	/// <param name="username">The QuestDb username.</param>
	/// <param name="password">The QuestDb password.</param>
	public QuestDbConfiguration(
		string? username = null,
		string? password = null)
	{
		// The builder always fills these; only a partial configuration lacks them until it is merged.
		Username = username!;
		Password = password!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public QuestDbConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public QuestDbConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public QuestDbConfiguration(QuestDbConfiguration resourceConfiguration)
		: this(new QuestDbConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public QuestDbConfiguration(QuestDbConfiguration oldValue, QuestDbConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
	}

	/// <summary>
	/// Gets the QuestDb username.
	/// </summary>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the QuestDb password.
	/// </summary>
	public string Password { get; } = null!;
}
