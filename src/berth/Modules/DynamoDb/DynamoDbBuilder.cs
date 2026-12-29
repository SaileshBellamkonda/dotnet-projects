// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.DynamoDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class DynamoDbBuilder : ContainerBuilder<DynamoDbBuilder, DynamoDbContainer, DynamoDbConfiguration>
{
	/// <summary>
	/// The port that DynamoDB Local listens on in the container.
	/// </summary>
	public const ushort DYNAMO_DB_PORT = 8000;

	/// <summary>
	/// Initializes a new instance of the <see cref="DynamoDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>amazon/dynamodb-local:1.21.0@sha256:bd10279256d657b3637862ab813b3b7f1c3438395ac318ccd99b62c17f35d2d3</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/amazon/dynamodb-local/tags" />.
	/// <include file="DynamoDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public DynamoDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DynamoDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/amazon/dynamodb-local/tags" />.
	/// <include file="DynamoDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public DynamoDbBuilder(IImage image)
		: this(new DynamoDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DynamoDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private DynamoDbBuilder(DynamoDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override DynamoDbConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override DynamoDbContainer Build()
	{
		Validate();
		return new DynamoDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override DynamoDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(DYNAMO_DB_PORT, true)
			.WithConnectionStringProvider(() => new DynamoDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/").ForPort(DYNAMO_DB_PORT).ForStatusCode(HttpStatusCode.BadRequest)));
	}

	/// <inheritdoc />
	protected override DynamoDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new DynamoDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override DynamoDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new DynamoDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override DynamoDbBuilder Merge(DynamoDbConfiguration oldValue, DynamoDbConfiguration newValue)
	{
		return new DynamoDbBuilder(new DynamoDbConfiguration(oldValue, newValue));
	}
}
