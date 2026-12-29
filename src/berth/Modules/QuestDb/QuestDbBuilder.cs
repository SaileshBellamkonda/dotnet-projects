// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.QuestDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class QuestDbBuilder : ContainerBuilder<QuestDbBuilder, QuestDbContainer, QuestDbConfiguration>
{
	/// <summary>
	/// The port that the server listens on for the PostgreSQL wire protocol in the container.
	/// </summary>
	public const ushort QUEST_DB_PG_PORT = 8812;

	/// <summary>
	/// The port that the server listens on for HTTP requests in the container.
	/// </summary>
	public const ushort QUEST_DB_HTTP_PORT = 9000;

	/// <summary>
	/// The port that the server listens on for the InfluxDB line protocol in the container.
	/// </summary>
	public const ushort QUEST_DB_INFLUX_LINE_PORT = 9009;

	/// <summary>
	/// The user that is set when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "quest";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "quest";

	/// <summary>
	/// The database name of the connection string.
	/// </summary>
	public const string DEFAULT_DATABASE = "qdb";

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>questdb/questdb:10.0.1@sha256:67eaed863ebb2383227919ea9a5499a4a39ceca3862c20b974c84a10e11cdf89</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/questdb/questdb/tags" />.
	/// <include file="QuestDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public QuestDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/questdb/questdb/tags" />.
	/// <include file="QuestDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public QuestDbBuilder(IImage image)
		: this(new QuestDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="QuestDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private QuestDbBuilder(QuestDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override QuestDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the QuestDb username.
	/// </summary>
	/// <remarks>
	/// <include file="QuestDbBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The QuestDb username.</param>
	/// <returns>A configured instance of <see cref="QuestDbBuilder" />.</returns>
	public QuestDbBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new QuestDbConfiguration(username: username))
			.WithEnvironment("QDB_PG_USER", username);
	}

	/// <summary>
	/// Sets the QuestDb password.
	/// </summary>
	/// <remarks>
	/// <include file="QuestDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The QuestDb password.</param>
	/// <returns>A configured instance of <see cref="QuestDbBuilder" />.</returns>
	public QuestDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new QuestDbConfiguration(password: password))
			.WithEnvironment("QDB_PG_PASSWORD", password);
	}

	/// <inheritdoc />
	public override QuestDbContainer Build()
	{
		Validate();
		return new QuestDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override QuestDbBuilder Init()
	{
		return base.Init()
			.WithPortBinding(QUEST_DB_PG_PORT, true)
			.WithPortBinding(QUEST_DB_HTTP_PORT, true)
			.WithPortBinding(QUEST_DB_INFLUX_LINE_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new QuestDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/").ForPort(QUEST_DB_HTTP_PORT)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override QuestDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new QuestDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override QuestDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new QuestDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override QuestDbBuilder Merge(QuestDbConfiguration oldValue, QuestDbConfiguration newValue)
	{
		return new QuestDbBuilder(new QuestDbConfiguration(oldValue, newValue));
	}
}
