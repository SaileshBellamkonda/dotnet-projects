// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ServiceBus;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ServiceBusBuilder : ContainerBuilder<ServiceBusBuilder, ServiceBusContainer, ServiceBusConfiguration>
{
	/// <summary>
	/// The network alias of the emulator container.
	/// </summary>
	public const string SERVICE_BUS_NETWORK_ALIAS = "servicebus-container";

	/// <summary>
	/// The network alias of the SQL Server container that the builder creates.
	/// </summary>
	public const string DATABASE_NETWORK_ALIAS = "database-container";

	/// <summary>
	/// The port of the AMQP endpoint in the container.
	/// </summary>
	public const ushort SERVICE_BUS_PORT = 5672;

	/// <summary>
	/// The port of the HTTP endpoint in the container.
	/// </summary>
	public const ushort SERVICE_BUS_HTTP_PORT = 5300;

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3</c>, version 1.0.0, published on 2026-07-01).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/azure-messaging/servicebus-emulator/tags" />.
	/// <include file="ServiceBusBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ServiceBusBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/azure-messaging/servicebus-emulator/tags" />.
	/// <include file="ServiceBusBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ServiceBusBuilder(IImage image)
		: this(new ServiceBusConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ServiceBusBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ServiceBusBuilder(ServiceBusConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ServiceBusConfiguration DockerResourceConfiguration { get; }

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
	/// When <paramref name="acceptLicenseAgreement" /> is set to <c>true</c>, the Azure Service Bus Emulator <see href="https://github.com/Azure/azure-service-bus-emulator-installer/blob/main/EMULATOR_EULA.txt">license</see> is accepted.
	/// </remarks>
	/// <param name="acceptLicenseAgreement">A boolean value indicating whether the Azure Service Bus Emulator license agreement is accepted.</param>
	/// <returns>A configured instance of <see cref="ServiceBusBuilder" />.</returns>
	public override ServiceBusBuilder WithAcceptLicenseAgreement(bool acceptLicenseAgreement)
	{
		var licenseAgreement = acceptLicenseAgreement ? AcceptLicenseAgreement : DeclineLicenseAgreement;
		return WithEnvironment(AcceptLicenseAgreementEnvVar, licenseAgreement);
	}

	/// <summary>
	/// Sets the dependent MSSQL container for the Azure Service Bus Emulator.
	/// </summary>
	/// <remarks>
	/// This method allows an existing MSSQL container to be attached to the Azure Service
	/// Bus Emulator. The containers must be on the same network to enable communication
	/// between them.
	/// </remarks>
	/// <param name="network">The network to connect the container to.</param>
	/// <param name="container">The MSSQL container.</param>
	/// <param name="networkAlias">The MSSQL container network alias.</param>
	/// <param name="password">The MSSQL container password.</param>
	/// <returns>A configured instance of <see cref="ServiceBusBuilder" />.</returns>
	public ServiceBusBuilder WithMsSqlContainer(
		INetwork network,
		MsSqlContainer container,
		string networkAlias,
		string password = MsSqlBuilder.DEFAULT_PASSWORD)
	{
		return Merge(DockerResourceConfiguration, new ServiceBusConfiguration(databaseContainer: container))
			.DependsOn(container)
			.WithNetwork(network)
			.WithNetworkAliases(SERVICE_BUS_NETWORK_ALIAS)
			.WithEnvironment("SQL_SERVER", networkAlias)
			.WithEnvironment("MSSQL_SA_PASSWORD", password);
	}

	/// <summary>
	/// Sets the configuration for the Azure Service Bus Emulator.
	/// </summary>
	/// <remarks>
	/// Default emulator configuration: https://learn.microsoft.com/en-us/azure/service-bus-messaging/test-locally-with-service-bus-emulator?tabs=automated-script#interact-with-the-emulator.
	/// </remarks>
	/// <param name="configFilePath">The path to the JSON file containing the Azure Service Bus Emulator configuration.</param>
	/// <returns>A configured instance of <see cref="ServiceBusBuilder" />.</returns>
	public ServiceBusBuilder WithConfig(string configFilePath)
	{
		return WithResourceMapping(new FileInfo(configFilePath), new FileInfo("/ServiceBus_Emulator/ConfigFiles/Config.json"));
	}

	/// <inheritdoc />
	public override ServiceBusContainer Build()
	{
		Validate();
		ValidateLicenseAgreement();

		if (DockerResourceConfiguration.DatabaseContainer != null)
		{
			return new ServiceBusContainer(DockerResourceConfiguration);
		}

		// If the user has not provided an existing MSSQL container instance,
		// we configure one.
		var network = CreateSidecarNetwork();

		MsSqlContainer container = ConfigureSidecar(new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04@sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74"))
			.WithNetwork(network)
			.WithNetworkAliases(DATABASE_NETWORK_ALIAS)
			.Build();

		var serviceBusBuilder = WithMsSqlContainer(network, container, DATABASE_NETWORK_ALIAS);
		return new ServiceBusContainer(serviceBusBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ServiceBusBuilder Init()
	{
		return base.Init()
			.WithPortBinding(SERVICE_BUS_PORT, true)
			.WithPortBinding(SERVICE_BUS_HTTP_PORT, true)
			.WithEnvironment("SQL_WAIT_INTERVAL", "0")
			.WithConnectionStringProvider(() => new ServiceBusConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer()
				// https://github.com/Azure/azure-event-hubs-emulator-installer/issues/69#issuecomment-3762895979.
				.UntilMessageIsLogged("Emulator Service is Successfully Up!")
				.UntilHttpRequestIsSucceeded(request =>
					request.ForPort(SERVICE_BUS_HTTP_PORT).ForPath("/health")));
	}

	/// <inheritdoc />
	protected override ServiceBusBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ServiceBusConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ServiceBusBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ServiceBusConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ServiceBusBuilder Merge(ServiceBusConfiguration oldValue, ServiceBusConfiguration newValue)
	{
		return new ServiceBusBuilder(new ServiceBusConfiguration(oldValue, newValue));
	}
}
