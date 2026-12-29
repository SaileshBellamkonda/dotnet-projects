// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CosmosDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class CosmosDbBuilder : ContainerBuilder<CosmosDbBuilder, CosmosDbContainer, CosmosDbConfiguration>
{
	/// <summary>
	/// The port that the emulator listens on in the container.
	/// </summary>
	public const ushort COSMOS_DB_PORT = 8081;

	/// <summary>
	/// The published account key of the emulator.
	/// </summary>
	public const string DEFAULT_ACCOUNT_KEY = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";

	/// <summary>
	/// Initializes a new instance of the <see cref="CosmosDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-preview@sha256:84c17aaea89478e4bad9a6136ef3980952c4e19d482d82306c8d756127082c37</c>, release EN20261202).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/azure-cosmosdb-emulator" />.
	/// <include file="CosmosDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CosmosDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CosmosDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/microsoft/azure-cosmosdb-emulator" />.
	/// <include file="CosmosDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CosmosDbBuilder(IImage image)
		: this(new CosmosDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CosmosDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private CosmosDbBuilder(CosmosDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override CosmosDbConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override CosmosDbContainer Build()
	{
		Validate();
		return new CosmosDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override CosmosDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(COSMOS_DB_PORT, true)
			.WithEnvironment("ENABLE_EXPLORER", "false")
			.WithEnvironment("ENABLE_TELEMETRY", "false")
			.WithConnectionStringProvider(() => new CosmosDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Started"));
	}

	/// <inheritdoc />
	protected override CosmosDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CosmosDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CosmosDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CosmosDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CosmosDbBuilder Merge(CosmosDbConfiguration oldValue, CosmosDbConfiguration newValue)
	{
		return new CosmosDbBuilder(new CosmosDbConfiguration(oldValue, newValue));
	}
}
