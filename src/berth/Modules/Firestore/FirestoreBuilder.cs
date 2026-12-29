// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Firestore;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class FirestoreBuilder : ContainerBuilder<FirestoreBuilder, FirestoreContainer, FirestoreConfiguration>
{
	/// <summary>
	/// The port of the emulator in the container.
	/// </summary>
	public const ushort FIRESTORE_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="FirestoreBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators@sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="FirestoreBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FirestoreBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirestoreBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://console.cloud.google.com/artifacts/docker/google.com:cloudsdktool/us/gcr.io/google-cloud-cli" />.
	/// <include file="FirestoreBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public FirestoreBuilder(IImage image)
		: this(new FirestoreConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FirestoreBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private FirestoreBuilder(FirestoreConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override FirestoreConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override FirestoreContainer Build()
	{
		Validate();
		return new FirestoreContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override FirestoreBuilder Init()
	{
		return base.Init()
			.WithPortBinding(FIRESTORE_PORT, true)
			.WithEntrypoint("gcloud")
			.WithCommand("beta", "emulators", "firestore", "start", "--host-port", "0.0.0.0:" + FIRESTORE_PORT)
			.WithConnectionStringProvider(() => new FirestoreConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("(?s).*running.*$"));
	}

	/// <inheritdoc />
	protected override FirestoreBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FirestoreConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FirestoreBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new FirestoreConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override FirestoreBuilder Merge(FirestoreConfiguration oldValue, FirestoreConfiguration newValue)
	{
		return new FirestoreBuilder(new FirestoreConfiguration(oldValue, newValue));
	}
}
