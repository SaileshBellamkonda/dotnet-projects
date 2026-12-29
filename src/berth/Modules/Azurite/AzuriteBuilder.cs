// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Azurite;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class AzuriteBuilder : ContainerBuilder<AzuriteBuilder, AzuriteContainer, AzuriteConfiguration>
{
	/// <summary>
	/// The port of the Blob service in the container.
	/// </summary>
	public const ushort BLOB_PORT = 10000;

	/// <summary>
	/// The port of the Queue service in the container.
	/// </summary>
	public const ushort QUEUE_PORT = 10001;

	/// <summary>
	/// The port of the Table service in the container.
	/// </summary>
	public const ushort TABLE_PORT = 10002;

	/// <summary>
	/// The name of the development storage account of Azurite.
	/// </summary>
	public const string ACCOUNT_NAME = "devstoreaccount1";

	/// <summary>
	/// The published key of the development storage account of Azurite.
	/// </summary>
	public const string ACCOUNT_KEY = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";

	private const string CERTIFICATE_FILE_PATH = "/azurite/certs/server.crt";

	private const string CERTIFICATE_KEY_FILE_PATH = "/azurite/certs/server.key";

	private static readonly HashSet<AzuriteService> EnabledServices = new HashSet<AzuriteService>();

	static AzuriteBuilder()
	{
		EnabledServices.Add(AzuriteService.Blob);
		EnabledServices.Add(AzuriteService.Queue);
		EnabledServices.Add(AzuriteService.Table);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/azure-storage/azurite:3.28.0@sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/azure-storage-azurite" />.
	/// <include file="AzuriteBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public AzuriteBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteBuilder" /> class.
	/// </summary>
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/azure-storage-azurite" />.
	/// <include file="AzuriteBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public AzuriteBuilder(IImage image)
		: this(new AzuriteConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private AzuriteBuilder(AzuriteConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override AzuriteConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Enables in-memory persistence.
	/// </summary>
	/// <remarks>
	/// By default, the in-memory is limited to 50% of the total memory on the container.
	/// </remarks>
	/// <param name="megabytes">An optional in-memory limit in megabytes.</param>
	/// <returns>A configured instance of <see cref="AzuriteBuilder" />.</returns>
	public AzuriteBuilder WithInMemoryPersistence(float? megabytes = null)
	{
		if (megabytes.HasValue)
		{
			return WithCommand("--inMemoryPersistence", "--extentMemoryLimit", megabytes.Value.ToString(CultureInfo.InvariantCulture));
		}
		else
		{
			return WithCommand("--inMemoryPersistence");
		}
	}

	/// <summary>
	/// Enables HTTPS for Azurite.
	/// </summary>
	/// <remarks>
	/// The Blob, Queue and Table endpoints, including the connection string,
	/// use the <c>https</c> scheme. The client must trust the server certificate.
	/// </remarks>
	/// <param name="certificateFilePath">The SSL certificate file in PEM format.</param>
	/// <param name="certificateKeyFilePath">The SSL certificate private key file in PEM format.</param>
	/// <returns>A configured instance of <see cref="AzuriteBuilder" />.</returns>
	public override AzuriteBuilder WithSsl(FilePath certificateFilePath, FilePath certificateKeyFilePath)
	{
		var sslCertificate = new SslCertificate(certificateFilePath, certificateKeyFilePath);
		return Merge(DockerResourceConfiguration, new AzuriteConfiguration(sslCertificate: sslCertificate));
	}

	/// <inheritdoc />
	public override AzuriteContainer Build()
	{
		Validate();

		var azuriteBuilder = this;

		// Set whenever TLS is enabled, which is the only case that reads it.
		var sslCertificate = DockerResourceConfiguration.SslCertificate!;

		if (DockerResourceConfiguration.TlsEnabled)
		{
			azuriteBuilder = azuriteBuilder
				.WithResourceMapping(sslCertificate.CertificateFilePath, FilePath.Of(CERTIFICATE_FILE_PATH), fileMode: Unix.FILE_MODE600)
				.WithResourceMapping(sslCertificate.CertificateKeyFilePath, FilePath.Of(CERTIFICATE_KEY_FILE_PATH), fileMode: Unix.FILE_MODE600)
				.WithCommand("--cert", CERTIFICATE_FILE_PATH)
				.WithCommand("--key", CERTIFICATE_KEY_FILE_PATH);
		}

		var waitStrategy = Wait.ForUnixContainer();

		if (EnabledServices.Contains(AzuriteService.Blob))
		{
			waitStrategy = waitStrategy.UntilMessageIsLogged("Blob service is successfully listening");
		}

		if (EnabledServices.Contains(AzuriteService.Queue))
		{
			waitStrategy = waitStrategy.UntilMessageIsLogged("Queue service is successfully listening");
		}

		if (EnabledServices.Contains(AzuriteService.Table))
		{
			waitStrategy = waitStrategy.UntilMessageIsLogged("Table service is successfully listening");
		}

		// By default, the base builder waits until the container is running. However, for Azurite, a more advanced waiting strategy is necessary that requires access to the enabled services.
		// If the user does not provide a custom waiting strategy, append the default Azurite waiting strategy.
		azuriteBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? azuriteBuilder : azuriteBuilder.WithWaitStrategy(waitStrategy);
		return new AzuriteContainer(azuriteBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override AzuriteBuilder Init()
	{
		return base.Init()
			.WithPortBinding(BLOB_PORT, true)
			.WithPortBinding(QUEUE_PORT, true)
			.WithPortBinding(TABLE_PORT, true)
			.WithEntrypoint("azurite")
			.WithCommand("--blobHost", "0.0.0.0", "--queueHost", "0.0.0.0", "--tableHost", "0.0.0.0")
			.WithConnectionStringProvider(() => new AzuriteConnectionStringProvider());
	}

	/// <inheritdoc />
	protected override AzuriteBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new AzuriteConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override AzuriteBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new AzuriteConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override AzuriteBuilder Merge(AzuriteConfiguration oldValue, AzuriteConfiguration newValue)
	{
		return new AzuriteBuilder(new AzuriteConfiguration(oldValue, newValue));
	}
}
