// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Sftp;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class SftpConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SftpConfiguration" /> class.
	/// </summary>
	/// <param name="username">The Sftp username.</param>
	/// <param name="password">The Sftp password.</param>
	/// <param name="uploadDirectory">The directory to which files are uploaded.</param>
	public SftpConfiguration(
		string? username = null,
		string? password = null,
		string? uploadDirectory = null)
	{
		// The builder always fills these; only a partial configuration lacks them until it is merged.
		Username = username!;
		Password = password!;
		UploadDirectory = uploadDirectory!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public SftpConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public SftpConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public SftpConfiguration(SftpConfiguration resourceConfiguration)
		: this(new SftpConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public SftpConfiguration(SftpConfiguration oldValue, SftpConfiguration newValue)
		: base(oldValue, newValue)
	{
		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
		UploadDirectory = BuildConfiguration.Combine(oldValue.UploadDirectory, newValue.UploadDirectory);
	}

	/// <summary>
	/// Gets the Sftp username.
	/// </summary>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the Sftp password.
	/// </summary>
	public string Password { get; } = null!;

	/// <summary>
	/// Gets the directory to which files are uploaded.
	/// </summary>
	public string UploadDirectory { get; } = null!;
}
