// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.LowkeyVault;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class LowkeyVaultBuilder : ContainerBuilder<LowkeyVaultBuilder, LowkeyVaultContainer, LowkeyVaultConfiguration>
{
	private static readonly string[] RelaxedPortsArguments = ["--LOWKEY_VAULT_RELAXED_PORTS=true"];

	/// <summary>
	/// The port that the vault listens on in the container.
	/// </summary>
	public const ushort LOWKEY_VAULT_PORT = 8443;

	/// <summary>
	/// The port of the token and metadata endpoints in the container.
	/// </summary>
	public const ushort LOWKEY_VAULT_TOKEN_PORT = 8080;

	/// <summary>
	/// Initializes a new instance of the <see cref="LowkeyVaultBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>nagyesta/lowkey-vault:2.7.1-ubi9-minimal@sha256:68405f7d648478f2fd797e347f8eba295cb02cfa2acdb55b9ab1050bc8147021</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/nagyesta/lowkey-vault/tags" />.
	/// <include file="LowkeyVaultBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public LowkeyVaultBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LowkeyVaultBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/nagyesta/lowkey-vault/tags" />.
	/// <include file="LowkeyVaultBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public LowkeyVaultBuilder(IImage image)
		: this(new LowkeyVaultConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="LowkeyVaultBuilder" /> class.
	/// </summary>
	/// <param name="dockerResourceConfiguration">The Docker resource configuration.</param>
	private LowkeyVaultBuilder(LowkeyVaultConfiguration dockerResourceConfiguration)
		: base(dockerResourceConfiguration)
	{
		DockerResourceConfiguration = dockerResourceConfiguration;
	}

	/// <inheritdoc />
	protected override LowkeyVaultConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Collects and appends Lowkey Vault arguments to the container start.
	/// </summary>
	/// <remarks>
	/// The method adds the provided arguments to the <c>LOWKEY_ARGS</c> environment variable.
	/// E.g. <c>--LOWKEY_DEBUG_REQUEST_LOG=true</c>.
	/// </remarks>
	/// <param name="arguments">The arguments to add to the <c>LOWKEY_ARGS</c> environment variable.</param>
	/// <returns>A configured instance of <see cref="LowkeyVaultBuilder" />.</returns>
	public LowkeyVaultBuilder WithArguments(IEnumerable<string> arguments)
	{
		return Merge(DockerResourceConfiguration, new LowkeyVaultConfiguration(arguments: arguments));
	}

	/// <inheritdoc />
	public override LowkeyVaultContainer Build()
	{
		Validate();

		var lowkeyVaultBusBuilder = WithEnvironment("LOWKEY_ARGS", string.Join(" ", DockerResourceConfiguration.Arguments));
		return new LowkeyVaultContainer(lowkeyVaultBusBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override LowkeyVaultBuilder Init()
	{
		return base.Init()
			.WithPortBinding(LOWKEY_VAULT_PORT, true)
			.WithPortBinding(LOWKEY_VAULT_TOKEN_PORT, true)
			.WithArguments(RelaxedPortsArguments)
			.WithConnectionStringProvider(() => new LowkeyVaultConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("(?s).*Started LowkeyVaultApp.*$"));
	}

	/// <inheritdoc />
	protected override LowkeyVaultBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new LowkeyVaultConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override LowkeyVaultBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new LowkeyVaultConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override LowkeyVaultBuilder Merge(LowkeyVaultConfiguration oldValue, LowkeyVaultConfiguration newValue)
	{
		return new LowkeyVaultBuilder(new LowkeyVaultConfiguration(oldValue, newValue));
	}
}
