// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.MongoDbAtlasLocal;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class MongoDbAtlasLocalConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbAtlasLocalConfiguration" /> class.
	/// </summary>
	/// <param name="username">The MongoDb Atlas Local username.</param>
	/// <param name="password">The MongoDb Atlas Local password.</param>
	/// <param name="initScriptFilePaths">The host file paths of the init scripts.</param>
	/// <param name="initScriptContents">The file names and contents of the init scripts.</param>
	public MongoDbAtlasLocalConfiguration(
		string? username = null,
		string? password = null,
		IEnumerable<string>? initScriptFilePaths = null,
		IEnumerable<KeyValuePair<string, string>>? initScriptContents = null)
	{
		Username = username!;
		Password = password!;
		InitScriptFilePaths = initScriptFilePaths!;
		InitScriptContents = initScriptContents!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbAtlasLocalConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbAtlasLocalConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbAtlasLocalConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbAtlasLocalConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbAtlasLocalConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MongoDbAtlasLocalConfiguration(MongoDbAtlasLocalConfiguration resourceConfiguration)
		: this(new MongoDbAtlasLocalConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MongoDbAtlasLocalConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public MongoDbAtlasLocalConfiguration(MongoDbAtlasLocalConfiguration oldValue, MongoDbAtlasLocalConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
		InitScriptFilePaths = BuildConfiguration.Combine(oldValue.InitScriptFilePaths, newValue.InitScriptFilePaths);
		InitScriptContents = BuildConfiguration.Combine(oldValue.InitScriptContents, newValue.InitScriptContents);
	}

	/// <summary>
	/// Gets the MongoDb Atlas Local username.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the MongoDb Atlas Local password.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public string Password { get; } = null!;

	/// <summary>
	/// Gets the host file paths of the init scripts.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public IEnumerable<string> InitScriptFilePaths { get; } = null!;

	/// <summary>
	/// Gets the file names and contents of the init scripts.
	/// </summary>
	/// <value>Set on every built configuration.</value>
	public IEnumerable<KeyValuePair<string, string>> InitScriptContents { get; } = null!;
}
