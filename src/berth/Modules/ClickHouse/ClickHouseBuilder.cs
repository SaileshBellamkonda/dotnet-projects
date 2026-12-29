// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ClickHouse;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ClickHouseBuilder : ContainerBuilder<ClickHouseBuilder, ClickHouseContainer, ClickHouseConfiguration>
{
	/// <summary>
	/// The port that the server listens on for the HTTP interface in the container.
	/// </summary>
	public const ushort HTTP_PORT = 8123;

	/// <summary>
	/// The port that the server listens on for the native protocol in the container.
	/// </summary>
	public const ushort NATIVE_PORT = 9000;

	/// <summary>
	/// The database that is used when none is set.
	/// </summary>
	public const string DEFAULT_DATABASE = "default";

	/// <summary>
	/// The user that is created when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "clickhouse";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "clickhouse";

	/// <summary>
	/// Initializes a new instance of the <see cref="ClickHouseBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>clickhouse/clickhouse-server:26.8-alpine@sha256:fafcca516bcb58be40b57d948e80b0e2cffa8d0dad3b8e1caa08043dc19ff5aa</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/clickhouse/tags" />.
	/// <include file="ClickHouseBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ClickHouseBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ClickHouseBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/clickhouse/tags" />.
	/// <include file="ClickHouseBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ClickHouseBuilder(IImage image)
		: this(new ClickHouseConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ClickHouseBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ClickHouseBuilder(ClickHouseConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ClickHouseConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the ClickHouse database.
	/// </summary>
	/// <remarks>
	/// <include file="ClickHouseBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The ClickHouse database.</param>
	/// <returns>A configured instance of <see cref="ClickHouseBuilder" />.</returns>
	public ClickHouseBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new ClickHouseConfiguration(database: database))
			.WithEnvironment("CLICKHOUSE_DB", database);
	}

	/// <summary>
	/// Sets the ClickHouse username.
	/// </summary>
	/// <remarks>
	/// <include file="ClickHouseBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The ClickHouse username.</param>
	/// <returns>A configured instance of <see cref="ClickHouseBuilder" />.</returns>
	public ClickHouseBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new ClickHouseConfiguration(username: username))
			.WithEnvironment("CLICKHOUSE_USER", username);
	}

	/// <summary>
	/// Sets the ClickHouse password.
	/// </summary>
	/// <remarks>
	/// <include file="ClickHouseBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The ClickHouse password.</param>
	/// <returns>A configured instance of <see cref="ClickHouseBuilder" />.</returns>
	public ClickHouseBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new ClickHouseConfiguration(password: password))
			.WithEnvironment("CLICKHOUSE_PASSWORD", password);
	}

	/// <inheritdoc />
	public override ClickHouseContainer Build()
	{
		Validate();
		return new ClickHouseContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ClickHouseBuilder Init()
	{
		return base.Init()
			.WithPortBinding(HTTP_PORT, true)
			.WithPortBinding(NATIVE_PORT, true)
			.WithDatabase(DEFAULT_DATABASE)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new ClickHouseConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPort(HTTP_PORT).ForResponseMessageMatching(IsNodeReadyAsync)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override ClickHouseBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ClickHouseConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ClickHouseBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ClickHouseConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ClickHouseBuilder Merge(ClickHouseConfiguration oldValue, ClickHouseConfiguration newValue)
	{
		return new ClickHouseBuilder(new ClickHouseConfiguration(oldValue, newValue));
	}

	private static async Task<bool> IsNodeReadyAsync(HttpResponseMessage response)
	{
		var content = await response.Content.ReadAsStringAsync()
			.ConfigureAwait(false);

		return "Ok.\n".Equals(content, StringComparison.OrdinalIgnoreCase);
	}
}
