// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Bigtable;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class BigtableBuilder : ContainerBuilder<BigtableBuilder, BigtableContainer, BigtableConfiguration>
{
	/// <summary>
	/// The port of the emulator in the container.
	/// </summary>
	public const ushort BIGTABLE_PORT = 9000;

	/// <summary>
	/// Initializes a new instance of the <see cref="BigtableBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators@sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="BigtableBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public BigtableBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigtableBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="BigtableBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public BigtableBuilder(IImage image)
		: this(new BigtableConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigtableBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private BigtableBuilder(BigtableConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override BigtableConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override BigtableContainer Build()
	{
		Validate();
		return new BigtableContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override BigtableBuilder Init()
	{
		return base.Init()
			.WithPortBinding(BIGTABLE_PORT, true)
			.WithEntrypoint("gcloud")
			.WithCommand("beta", "emulators", "bigtable", "start", "--host-port", "0.0.0.0:" + BIGTABLE_PORT)
			.WithConnectionStringProvider(() => new BigtableConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("(?s).*running.*$"));
	}

	/// <inheritdoc />
	protected override BigtableBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new BigtableConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override BigtableBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new BigtableConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override BigtableBuilder Merge(BigtableConfiguration oldValue, BigtableConfiguration newValue)
	{
		return new BigtableBuilder(new BigtableConfiguration(oldValue, newValue));
	}
}
