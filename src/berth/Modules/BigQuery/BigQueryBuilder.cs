// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.BigQuery;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class BigQueryBuilder : ContainerBuilder<BigQueryBuilder, BigQueryContainer, BigQueryConfiguration>
{
	/// <summary>
	/// The port of the REST API in the container.
	/// </summary>
	public const ushort BIG_QUERY_PORT = 9050;

	/// <summary>
	/// The project of the emulator unless another one is set.
	/// </summary>
	public const string DEFAULT_PROJECT_ID = "default";

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>ghcr.io/goccy/bigquery-emulator:0.4@sha256:967b9efed8c5d0228b8f0370ce37c387df8a799ad53a34c2e96f6a8dfcb0dda2</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://github.com/goccy/bigquery-emulator/pkgs/container/bigquery-emulator" />.
	/// <include file="BigQueryBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public BigQueryBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://github.com/goccy/bigquery-emulator/pkgs/container/bigquery-emulator" />.
	/// <include file="BigQueryBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public BigQueryBuilder(IImage image)
		: this(new BigQueryConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private BigQueryBuilder(BigQueryConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override BigQueryConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the project that the emulator serves.
	/// </summary>
	/// <param name="projectId">The project identifier.</param>
	/// <returns>A configured instance of <see cref="BigQueryBuilder" />.</returns>
	public BigQueryBuilder WithProject(string projectId)
	{
		return WithCommand("--project", projectId);
	}

	/// <inheritdoc />
	public override BigQueryContainer Build()
	{
		Validate();
		return new BigQueryContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override BigQueryBuilder Init()
	{
		return base.Init()
			.WithPortBinding(BIG_QUERY_PORT, true)
			.WithProject(DEFAULT_PROJECT_ID)
			.WithConnectionStringProvider(() => new BigQueryConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("(?s).*listening.*$"));
	}

	/// <inheritdoc />
	protected override BigQueryBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new BigQueryConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override BigQueryBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new BigQueryConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override BigQueryBuilder Merge(BigQueryConfiguration oldValue, BigQueryConfiguration newValue)
	{
		return new BigQueryBuilder(new BigQueryConfiguration(oldValue, newValue));
	}
}
