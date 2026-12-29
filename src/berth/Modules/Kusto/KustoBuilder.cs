// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Kusto;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
/// <remarks>
/// Builds a container running the Azure Data Explorer Kusto emulator:
/// https://learn.microsoft.com/azure/data-explorer/kusto-emulator-overview.
/// </remarks>
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class KustoBuilder : ContainerBuilder<KustoBuilder, KustoContainer, KustoConfiguration>
{
	/// <summary>
	/// The port that the emulator listens on in the container.
	/// </summary>
	public const ushort KUSTO_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="KustoBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/azuredataexplorer/kustainer-linux:latest@sha256:8ee6cfdc24cc9f247f12018240e71fbac6887514e25933e31485fe703b4e1cfc</c>, the latest tag as published on 2026-12-25).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://learn.microsoft.com/azure/data-explorer/kusto-emulator-overview" />.
	/// <include file="KustoBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public KustoBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KustoBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://learn.microsoft.com/azure/data-explorer/kusto-emulator-overview" />.
	/// <include file="KustoBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public KustoBuilder(IImage image)
		: this(new KustoConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="KustoBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private KustoBuilder(KustoConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override KustoConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	public override KustoContainer Build()
	{
		Validate();
		return new KustoContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override KustoBuilder Init()
	{
		return base.Init()
			.WithPortBinding(KUSTO_PORT, true)
			.WithEnvironment("ACCEPT_EULA", "Y")
			.WithConnectionStringProvider(() => new KustoConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request
				.WithMethod(HttpMethod.Post)
				.ForPort(KUSTO_PORT)
				.ForPath("/v1/rest/mgmt")
				.WithContent(() => new StringContent("{\"csl\":\".show cluster\"}", Encoding.UTF8, "application/json"))));
	}

	/// <inheritdoc />
	protected override KustoBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new KustoConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override KustoBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new KustoConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override KustoBuilder Merge(KustoConfiguration oldValue, KustoConfiguration newValue)
	{
		return new KustoBuilder(new KustoConfiguration(oldValue, newValue));
	}
}
