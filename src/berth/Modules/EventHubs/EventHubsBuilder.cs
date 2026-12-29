// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.EventHubs;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class EventHubsBuilder : ContainerBuilder<EventHubsBuilder, EventHubsContainer, EventHubsConfiguration>
{
	/// <summary>
	/// The network alias of the emulator container.
	/// </summary>
	public const string EVENT_HUBS_NETWORK_ALIAS = "eventhubs-container";

	/// <summary>
	/// The network alias of the Azurite container that the builder creates.
	/// </summary>
	public const string AZURITE_NETWORK_ALIAS = "azurite-container";

	/// <summary>
	/// The port of the AMQP endpoint in the container.
	/// </summary>
	public const ushort EVENT_HUBS_PORT = 5672;

	/// <summary>
	/// The port of the HTTP endpoint in the container.
	/// </summary>
	public const ushort EVENT_HUBS_HTTP_PORT = 5300;

	/// <summary>
	/// Initializes a new instance of the <see cref="EventHubsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/azure-messaging/eventhubs-emulator:latest@sha256:be413f0d59541621879e6d197d73f64f3b3ac5fa45861641fdc1430252b8b44b</c>, version 1.0.0, published on 2026-06-30).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/azure-messaging/eventhubs-emulator/tags" />.
	/// <include file="EventHubsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public EventHubsBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EventHubsBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/azure-messaging/eventhubs-emulator/tags" />.
	/// <include file="EventHubsBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public EventHubsBuilder(IImage image)
		: this(new EventHubsConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EventHubsBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private EventHubsBuilder(EventHubsConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override EventHubsConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	protected override string AcceptLicenseAgreementEnvVar { get; } = "ACCEPT_EULA";

	/// <inheritdoc />
	protected override string AcceptLicenseAgreement { get; } = "Y";

	/// <inheritdoc />
	protected override string DeclineLicenseAgreement { get; } = "N";

	/// <summary>
	/// Accepts the license agreement.
	/// </summary>
	/// <remarks>
	/// When <paramref name="acceptLicenseAgreement" /> is set to <c>true</c>, the Azure Event Hubs Emulator <see href="https://github.com/Azure/azure-event-hubs-emulator-installer/blob/main/EMULATOR_EULA.md">license</see> is accepted.
	/// </remarks>
	/// <param name="acceptLicenseAgreement">A boolean value indicating whether the Azure Event Hubs Emulator license agreement is accepted.</param>
	/// <returns>A configured instance of <see cref="EventHubsBuilder" />.</returns>
	public override EventHubsBuilder WithAcceptLicenseAgreement(bool acceptLicenseAgreement)
	{
		var licenseAgreement = acceptLicenseAgreement ? AcceptLicenseAgreement : DeclineLicenseAgreement;
		return WithEnvironment(AcceptLicenseAgreementEnvVar, licenseAgreement);
	}

	/// <summary>
	/// Sets the dependent Azurite container for the Azure Event Hubs Emulator.
	/// </summary>
	/// <remarks>
	/// This method allows an existing Azurite container to be attached to the Azure Event
	/// Hubs Emulator. The containers must be on the same network to enable communication
	/// between them.
	/// </remarks>
	/// <param name="network">The network to connect the container to.</param>
	/// <param name="container">The Azurite container.</param>
	/// <param name="networkAlias">The Azurite container network alias.</param>
	/// <returns>A configured instance of <see cref="EventHubsBuilder" />.</returns>
	public EventHubsBuilder WithAzuriteContainer(
		INetwork network,
		AzuriteContainer container,
		string networkAlias)
	{
		return Merge(DockerResourceConfiguration, new EventHubsConfiguration(azuriteContainer: container))
			.DependsOn(container)
			.WithNetwork(network)
			.WithNetworkAliases(EVENT_HUBS_NETWORK_ALIAS)
			.WithEnvironment("BLOB_SERVER", networkAlias)
			.WithEnvironment("METADATA_SERVER", networkAlias);
	}

	/// <summary>
	/// Sets the Azure Event Hubs Emulator configuration.
	/// </summary>
	/// <param name="serviceConfiguration">The service configuration.</param>
	/// <returns>A configured instance of <see cref="EventHubsBuilder" />.</returns>
	public EventHubsBuilder WithConfigurationBuilder(EventHubsServiceConfiguration serviceConfiguration)
	{
		ArgumentNullException.ThrowIfNull(serviceConfiguration);

		var resourceContent = Encoding.Default.GetBytes(serviceConfiguration.Build());
		return Merge(DockerResourceConfiguration, new EventHubsConfiguration(serviceConfiguration: serviceConfiguration))
			.WithResourceMapping(resourceContent, FilePath.Of("Eventhubs_Emulator/ConfigFiles/Config.json"));
	}

	/// <inheritdoc />
	public override EventHubsContainer Build()
	{
		Validate();
		ValidateLicenseAgreement();

		if (DockerResourceConfiguration.AzuriteContainer != null)
		{
			return new EventHubsContainer(DockerResourceConfiguration);
		}

		// If the user has not provided an existing Azurite container instance,
		// we configure one.
		var network = CreateSidecarNetwork();

		AzuriteContainer container = ConfigureSidecar(new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.28.0@sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375"))
			.WithNetwork(network)
			.WithNetworkAliases(AZURITE_NETWORK_ALIAS)
			.Build();

		var eventHubsBuilder = WithAzuriteContainer(network, container, AZURITE_NETWORK_ALIAS);
		return new EventHubsContainer(eventHubsBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.ServiceConfiguration, nameof(DockerResourceConfiguration.ServiceConfiguration))
			.NotNull()
			// NotNull threw already, so the value is there.
			.ThrowIf(argument => !argument.Value!.Validate(), _ => new ArgumentException("The service configuration of the Azure Event Hubs Emulator is invalid."));
	}

	/// <inheritdoc />
	protected override EventHubsBuilder Init()
	{
		return base.Init()
			.WithPortBinding(EVENT_HUBS_PORT, true)
			.WithPortBinding(EVENT_HUBS_HTTP_PORT, true)
			.WithConnectionStringProvider(() => new EventHubsConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer()
				// https://github.com/Azure/azure-event-hubs-emulator-installer/issues/69#issuecomment-3762895979.
				.UntilMessageIsLogged("Emulator Service is Successfully Up!")
				.UntilHttpRequestIsSucceeded(request =>
					request.ForPort(EVENT_HUBS_HTTP_PORT).ForPath("/health")));
	}

	/// <inheritdoc />
	protected override EventHubsBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new EventHubsConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override EventHubsBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new EventHubsConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override EventHubsBuilder Merge(EventHubsConfiguration oldValue, EventHubsConfiguration newValue)
	{
		return new EventHubsBuilder(new EventHubsConfiguration(oldValue, newValue));
	}
}
