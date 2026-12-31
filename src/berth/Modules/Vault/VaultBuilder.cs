// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Vault;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class VaultBuilder : ContainerBuilder<VaultBuilder, VaultContainer, VaultConfiguration>
{
	/// <summary>
	/// The port of the HTTP API in the container.
	/// </summary>
	public const ushort VAULT_PORT = 8200;

	/// <summary>
	/// The root token of the development server unless another one is set.
	/// </summary>
	public const string DEFAULT_ROOT_TOKEN = "root";

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>hashicorp/vault:2.2@sha256:df86384e9c87a4b5fdabfd7440a2f00ca5689cbc78742278d53900dec781bf0f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/hashicorp/vault/tags" />.
	/// <include file="VaultBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public VaultBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/hashicorp/vault/tags" />.
	/// <include file="VaultBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public VaultBuilder(IImage image)
		: this(new VaultConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="VaultBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private VaultBuilder(VaultConfiguration resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override VaultConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Vault root token.
	/// </summary>
	/// <remarks>
	/// The Vault CLI inside the container uses the same token.
	/// <include file="VaultBuilder.Generated.xml" path="doc/member[@name='WithRootToken(System.String)']/*" />
	/// </remarks>
	/// <param name="rootToken">The Vault root token.</param>
	/// <returns>A configured instance of <see cref="VaultBuilder" />.</returns>
	public VaultBuilder WithRootToken(string rootToken) => WithEnvironment("VAULT_DEV_ROOT_TOKEN_ID", rootToken)
			.WithEnvironment("VAULT_TOKEN", rootToken);

	/// <summary>
	/// Adds Vault CLI commands that run after the container has started.
	/// </summary>
	/// <remarks>
	/// The commands run in order, without the leading <c>vault</c>, for example
	/// <c>secrets enable transit</c>. The container start fails if a command fails.
	/// </remarks>
	/// <param name="initCommands">The Vault CLI commands.</param>
	/// <returns>A configured instance of <see cref="VaultBuilder" />.</returns>
	public VaultBuilder WithInitCommand(params string[] initCommands) => Merge(DockerResourceConfiguration, new VaultConfiguration(initCommands: initCommands));

	/// <inheritdoc />
	public override VaultContainer Build()
	{
		Validate();
		return new VaultContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override VaultBuilder Init() => base.Init()
			.WithLogMask(new Regex("""(?<=\s\w[\w.-]*=)(?:\\"[^"]*\\"|[^\s"\\]+)""", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
			.WithPortBinding(VAULT_PORT, true)
			.WithRootToken(DEFAULT_ROOT_TOKEN)
			.WithEnvironment("VAULT_ADDR", "http://0.0.0.0:" + VAULT_PORT)
			.WithCreateParameterModifier(parameterModifier => parameterModifier.HostConfig.CapAdd = ["IPC_LOCK"])
			.WithConnectionStringProvider(() => new VaultConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/v1/sys/health").ForPort(VAULT_PORT)))
			.WithStartupCallback(RunInitCommandsAsync);

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Environments["VAULT_DEV_ROOT_TOKEN_ID"], "RootToken")
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Environments["VAULT_TOKEN"], "RootToken")
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override VaultBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration) => Merge(DockerResourceConfiguration, new VaultConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override VaultBuilder Clone(IContainerConfiguration resourceConfiguration) => Merge(DockerResourceConfiguration, new VaultConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override VaultBuilder Merge(VaultConfiguration oldValue, VaultConfiguration newValue) => new(new VaultConfiguration(oldValue, newValue));

	/// <summary>
	/// Runs the configured Vault CLI init commands.
	/// </summary>
	/// <remarks>
	/// Vault runs in dev mode and keeps its data in memory. A restarted container
	/// starts without any data, so the init commands run on every start.
	/// </remarks>
	/// <param name="container">The container instance.</param>
	/// <param name="configuration">The container configuration.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the init commands have been executed.</returns>
	private static async Task RunInitCommandsAsync(VaultContainer container, VaultConfiguration configuration, CancellationToken ct)
	{
		if (!configuration.InitCommands.Any())
		{
			return;
		}

		WaitStrategy readiness = new(new WaitUntil());

		string initCommands = string.Join(" && ", configuration.InitCommands.Select(initCommand => "vault " + initCommand));

		// The startup callback runs before any wait strategy. Waiting here prevents running
		// the init commands while Vault is not accepting requests yet, which would otherwise
		// cause the container start to fail.
		await WaitStrategy.WaitUntilAsync(() => readiness.UntilAsync(container, ct), readiness.Interval, readiness.Timeout, readiness.Retries, ct)
			.ConfigureAwait(false);

		_ = await container.ExecAsync(["/bin/sh", "-c", initCommands], ct)
			.ThrowOnFailure()
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Waits until the <c>vault status</c> command reports that Vault is unsealed.
	/// </summary>
	/// <remarks>
	/// Uses the Vault CLI <c>status</c> command to detect readiness of the Vault container:
	/// https://developer.hashicorp.com/vault/docs/commands/status.
	/// </remarks>
	private sealed class WaitUntil : IWaitUntil
	{
		private static readonly string[] _command = ["vault", "status"];

		/// <inheritdoc />
		public async Task<bool> UntilAsync(IContainer container)
		{
			ExecResult execResult = await container.ExecAsync(_command)
				.ConfigureAwait(false);

			return 0L.Equals(execResult.ExitCode);
		}
	}
}
