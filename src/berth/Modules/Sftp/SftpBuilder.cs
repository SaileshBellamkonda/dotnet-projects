// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Sftp;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SftpBuilder : ContainerBuilder<SftpBuilder, SftpContainer, SftpConfiguration>
{
	/// <summary>
	/// The port of the SFTP server in the container.
	/// </summary>
	public const ushort SFTP_PORT = 22;

	/// <summary>
	/// The default user name.
	/// </summary>
	public const string DEFAULT_USERNAME = "sftp";

	/// <summary>
	/// The default password.
	/// </summary>
	public const string DEFAULT_PASSWORD = "sftp";

	/// <summary>
	/// The default directory of the user that accepts uploads.
	/// </summary>
	public const string DEFAULT_UPLOAD_DIRECTORY = "upload";

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>atmoz/sftp:alpine@sha256:cf3fbb95fb4577657af5962164a3dc020df68d56ad416014f5b9fafdec62dbb3</c>, the alpine tag as published on 2026-12-23).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/atmoz/sftp/tags" />.
	/// <include file="SftpBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public SftpBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/atmoz/sftp/tags" />.
	/// <include file="SftpBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public SftpBuilder(IImage image)
		: this(new SftpConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SftpBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private SftpBuilder(SftpConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override SftpConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Sftp username.
	/// </summary>
	/// <param name="username">The Sftp username.</param>
	/// <returns>A configured instance of <see cref="SftpBuilder" />.</returns>
	public SftpBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new SftpConfiguration(username: username));
	}

	/// <summary>
	/// Sets the Sftp password.
	/// </summary>
	/// <param name="password">The Sftp password.</param>
	/// <returns>A configured instance of <see cref="SftpBuilder" />.</returns>
	public SftpBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new SftpConfiguration(password: password));
	}

	/// <summary>
	/// Sets the directory to which files are uploaded.
	/// </summary>
	/// <param name="uploadDirectory">The upload directory.</param>
	/// <returns>A configured instance of <see cref="SftpBuilder" />.</returns>
	public SftpBuilder WithUploadDirectory(string uploadDirectory)
	{
		return Merge(DockerResourceConfiguration, new SftpConfiguration(uploadDirectory: uploadDirectory));
	}

	/// <inheritdoc />
	public override SftpContainer Build()
	{
		Validate();

		var sftpBuilder = WithCommand(string.Join(
			":",
			DockerResourceConfiguration.Username,
			DockerResourceConfiguration.Password,
			string.Empty,
			string.Empty,
			DockerResourceConfiguration.UploadDirectory));

		return new SftpContainer(sftpBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override SftpBuilder Init()
	{
		return base.Init()
			.WithPortBinding(SFTP_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithUploadDirectory(DEFAULT_UPLOAD_DIRECTORY)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server listening on .+"));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.UploadDirectory, nameof(DockerResourceConfiguration.UploadDirectory))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override SftpBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new SftpConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override SftpBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new SftpConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override SftpBuilder Merge(SftpConfiguration oldValue, SftpConfiguration newValue)
	{
		return new SftpBuilder(new SftpConfiguration(oldValue, newValue));
	}
}
