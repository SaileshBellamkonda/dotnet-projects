// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RustFs;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class RustFsBuilder : ContainerBuilder<RustFsBuilder, RustFsContainer, RustFsConfiguration>
{
	/// <summary>
	/// The port of the S3 API in the container.
	/// </summary>
	public const ushort RUST_FS_PORT = 9000;

	/// <summary>
	/// The access key the server starts with, unless another one is set.
	/// </summary>
	public const string DEFAULT_ACCESS_KEY = "rustfsadmin";

	/// <summary>
	/// The secret key the server starts with, unless another one is set.
	/// </summary>
	public const string DEFAULT_SECRET_KEY = "rustfsadmin";

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>rustfs/rustfs:1.1.0@sha256:2b7ab5b97481d4670de29826b09999ec809ad94e1825cec39642023477742620</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/rustfs/rustfs/tags" />.
	/// <include file="RustFsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RustFsBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/rustfs/rustfs/tags" />.
	/// <include file="RustFsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public RustFsBuilder(IImage image)
		: this(new RustFsConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private RustFsBuilder(RustFsConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override RustFsConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the access key of the server.
	/// </summary>
	/// <remarks>
	/// <include file="RustFsBuilder.Generated.xml" path="doc/member[@name='WithAccessKey(System.String)']/*" />
	/// </remarks>
	/// <param name="accessKey">The access key.</param>
	/// <returns>A configured instance of <see cref="RustFsBuilder" />.</returns>
	public RustFsBuilder WithAccessKey(string accessKey)
		=> Merge(DockerResourceConfiguration, new RustFsConfiguration(accessKey: accessKey))
			.WithEnvironment("RUSTFS_ACCESS_KEY", accessKey);

	/// <summary>
	/// Sets the secret key of the server.
	/// </summary>
	/// <remarks>
	/// <include file="RustFsBuilder.Generated.xml" path="doc/member[@name='WithSecretKey(System.String)']/*" />
	/// </remarks>
	/// <param name="secretKey">The secret key.</param>
	/// <returns>A configured instance of <see cref="RustFsBuilder" />.</returns>
	public RustFsBuilder WithSecretKey(string secretKey)
		=> Merge(DockerResourceConfiguration, new RustFsConfiguration(secretKey: secretKey))
			.WithEnvironment("RUSTFS_SECRET_KEY", secretKey);

	/// <inheritdoc />
	public override RustFsContainer Build()
	{
		Validate();
		return new RustFsContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override RustFsBuilder Init()
		=> base.Init()
			.WithPortBinding(RUST_FS_PORT, true)
			.WithAccessKey(DEFAULT_ACCESS_KEY)
			.WithSecretKey(DEFAULT_SECRET_KEY)
			.WithConnectionStringProvider(() => new RustFsConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/health/ready").ForPort(RUST_FS_PORT)));

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.AccessKey, nameof(DockerResourceConfiguration.AccessKey))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.SecretKey, nameof(DockerResourceConfiguration.SecretKey))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override RustFsBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		=> Merge(DockerResourceConfiguration, new RustFsConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override RustFsBuilder Clone(IContainerConfiguration resourceConfiguration)
		=> Merge(DockerResourceConfiguration, new RustFsConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override RustFsBuilder Merge(RustFsConfiguration oldValue, RustFsConfiguration newValue)
		=> new(new RustFsConfiguration(oldValue, newValue));
}
