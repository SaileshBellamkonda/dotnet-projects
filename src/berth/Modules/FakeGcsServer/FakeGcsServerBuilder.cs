// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.FakeGcsServer;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class FakeGcsServerBuilder : ContainerBuilder<FakeGcsServerBuilder, FakeGcsServerContainer, FakeGcsServerConfiguration>
{
	/// <summary>
	/// The port of the server in the container.
	/// </summary>
	public const ushort FAKE_GCS_SERVER_PORT = 4443;

	/// <summary>
	/// The path in the container of the script that starts the server.
	/// </summary>
	public const string STARTUP_SCRIPT_FILE_PATH = "/gb-berth.sh";

	/// <summary>
	/// Initializes a new instance of the <see cref="FakeGcsServerBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>fsouza/fake-gcs-server:1.47@sha256:0eeaaeba5385c7274e8b11a9ff145569799bf17fdb8ba69226a88ff231ad0b44</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/fsouza/fake-gcs-server/tags" />.
	/// <include file="FakeGcsServerBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FakeGcsServerBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FakeGcsServerBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/fsouza/fake-gcs-server/tags" />.
	/// <include file="FakeGcsServerBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FakeGcsServerBuilder(IImage image)
		: this(new FakeGcsServerConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FakeGcsServerBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private FakeGcsServerBuilder(FakeGcsServerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override FakeGcsServerConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override FakeGcsServerContainer Build()
	{
		Validate();
		return new FakeGcsServerContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override FakeGcsServerBuilder Init()
	{
		return base.Init()
			.WithPortBinding(FAKE_GCS_SERVER_PORT, true)
			.WithConnectionStringProvider(() => new FakeGcsServerConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("server started"))
			.WithStartupScript(container =>
			{
				const char lf = '\n';
				StringBuilder startupScript = new StringBuilder();
				startupScript.Append("#!/bin/sh");
				startupScript.Append(lf);
				startupScript.Append("fake-gcs-server ");
				startupScript.Append("-backend memory ");
				startupScript.Append("-scheme http ");
				// If we do not remove the trailing slash, uploading an object will result in an
				// error: HttpStatusCode.NotFound. The HTTP request appears incorrect. The
				// container logs indicate the presence of an extra slash: `PUT //upload/storage/v1`.
				startupScript.Append("-external-url " + new UriBuilder(Uri.UriSchemeHttp, container.Hostname, container.GetMappedPublicPort(FAKE_GCS_SERVER_PORT)).ToString().Trim('/'));
				return startupScript.ToString();
			});
	}

	/// <inheritdoc />
	protected override FakeGcsServerBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FakeGcsServerConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FakeGcsServerBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FakeGcsServerConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FakeGcsServerBuilder Merge(FakeGcsServerConfiguration oldValue, FakeGcsServerConfiguration newValue)
	{
		return new FakeGcsServerBuilder(new FakeGcsServerConfiguration(oldValue, newValue));
	}
}
