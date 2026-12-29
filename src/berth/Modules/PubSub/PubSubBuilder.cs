// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.PubSub;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class PubSubBuilder : ContainerBuilder<PubSubBuilder, PubSubContainer, PubSubConfiguration>
{
	/// <summary>
	/// The port of the emulator in the container.
	/// </summary>
	public const ushort PUB_SUB_PORT = 8085;

	/// <summary>
	/// Initializes a new instance of the <see cref="PubSubBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators@sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="PubSubBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PubSubBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PubSubBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="PubSubBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public PubSubBuilder(IImage image)
		: this(new PubSubConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PubSubBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private PubSubBuilder(PubSubConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override PubSubConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override PubSubContainer Build()
	{
		Validate();
		return new PubSubContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override PubSubBuilder Init()
	{
		return base.Init()
			.WithPortBinding(PUB_SUB_PORT, true)
			.WithEntrypoint("gcloud")
			.WithCommand("beta", "emulators", "pubsub", "start", "--host-port", "0.0.0.0:" + PUB_SUB_PORT)
			.WithConnectionStringProvider(() => new PubSubConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("(?s).*started.*$"));
	}

	/// <inheritdoc />
	protected override PubSubBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PubSubConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PubSubBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new PubSubConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override PubSubBuilder Merge(PubSubConfiguration oldValue, PubSubConfiguration newValue)
	{
		return new PubSubBuilder(new PubSubConfiguration(oldValue, newValue));
	}
}
