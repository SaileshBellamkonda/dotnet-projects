// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MsSql;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class MsSqlBuilder : ContainerBuilder<MsSqlBuilder, MsSqlContainer, MsSqlConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort MS_SQL_PORT = 1433;

	/// <summary>
	/// The database that is used when none is set.
	/// </summary>
	public const string DEFAULT_DATABASE = "master";

	/// <summary>
	/// The user of the server.
	/// </summary>
	public const string DEFAULT_USERNAME = "sa";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "yourStrong(!)Password";

	/// <summary>
	/// Initializes a new instance of the <see cref="MsSqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04@sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/mssql/server/tags" />.
	/// <include file="MsSqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MsSqlBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MsSqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://mcr.microsoft.com/en-us/artifact/mar/mssql/server/tags" />.
	/// <include file="MsSqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MsSqlBuilder(IImage image)
		: this(new MsSqlConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MsSqlBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private MsSqlBuilder(MsSqlConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override MsSqlConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the MsSql database.
	/// </summary>
	/// <remarks>
	/// The Docker image does not allow to configure the database. It is created
	/// as part of the startup callback, which runs before any wait strategy.
	/// <include file="MsSqlBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The MsSql database.</param>
	/// <returns>A configured instance of <see cref="MsSqlBuilder" />.</returns>
	public MsSqlBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new MsSqlConfiguration(database: database))
			.WithEnvironment("SQLCMDDBNAME", database);
	}

	/// <summary>
	/// Sets the MsSql password.
	/// </summary>
	/// <remarks>
	/// <include file="MsSqlBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The MsSql password.</param>
	/// <returns>A configured instance of <see cref="MsSqlBuilder" />.</returns>
	public MsSqlBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new MsSqlConfiguration(password: password))
			.WithEnvironment("MSSQL_SA_PASSWORD", password)
			.WithEnvironment("SQLCMDPASSWORD", password);
	}

	/// <inheritdoc />
	public override MsSqlContainer Build()
	{
		Validate();
		return new MsSqlContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override MsSqlBuilder Init()
	{
		return base.Init()
			.WithPortBinding(MS_SQL_PORT, true)
			.WithEnvironment("ACCEPT_EULA", "Y")
			.WithDatabase(DEFAULT_DATABASE)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new MsSqlConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil()))
			.WithStartupCallback(CreateDatabaseAsync);
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Database, nameof(DockerResourceConfiguration.Database))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override MsSqlBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MsSqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MsSqlBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MsSqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MsSqlBuilder Merge(MsSqlConfiguration oldValue, MsSqlConfiguration newValue)
	{
		return new MsSqlBuilder(new MsSqlConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Sets the MsSql username.
	/// </summary>
	/// <remarks>
	/// The Docker image does not allow to configure the username.
	/// </remarks>
	/// <param name="username">The MsSql username.</param>
	/// <returns>A configured instance of <see cref="MsSqlBuilder" />.</returns>
	private MsSqlBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new MsSqlConfiguration(username: username))
			.WithEnvironment("SQLCMDUSER", username);
	}

	/// <summary>
	/// Creates the configured MsSql database.
	/// </summary>
	/// <remarks>
	/// Creating the default database is skipped.
	/// </remarks>
	/// <param name="container">The container instance.</param>
	/// <param name="configuration">The container configuration.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the database has been created.</returns>
	private static async Task CreateDatabaseAsync(MsSqlContainer container, MsSqlConfiguration configuration, CancellationToken ct)
	{
		if (DEFAULT_DATABASE.Equals(configuration.Database, StringComparison.Ordinal))
		{
			return;
		}

		var readiness = new WaitStrategy(new WaitUntil());

		// The startup callback runs before any wait strategy. Waiting here prevents creating the
		// database while the MsSql instance is not accepting connections yet, which would
		// otherwise cause the container start to fail.
		await WaitStrategy.WaitUntilAsync(() => readiness.UntilAsync(container, ct), readiness.Interval, readiness.Timeout, readiness.Retries, ct)
			.ConfigureAwait(false);

		// The database name cannot be passed as the SQLCMDDBNAME scripting variable that
		// WithDatabase(string) sets. The -d option below overrides it with the default
		// database, which would resolve the statement against the wrong database.
		var database = configuration.Database;

		var sqlStatement = $"IF DB_ID('{database}') IS NULL BEGIN CREATE DATABASE [{database}] END";

		var sqlCmdFilePath = await container.GetSqlCmdFilePathAsync(ct)
			.ConfigureAwait(false);

		_ = await container.ExecAsync(new[] { sqlCmdFilePath, "-C", "-b", "-r", "1", "-d", DEFAULT_DATABASE, "-Q", sqlStatement }, ct)
			.ThrowOnFailure()
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Waits until the <c>sqlcmd</c> utility runs <c>SELECT 1;</c> successfully.
	/// </summary>
	/// <remarks>
	/// Uses the <c>sqlcmd</c> utility scripting variables to detect readiness of the MsSql container:
	/// https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility?view=sql-server-linux-ver15#sqlcmd-scripting-variables.
	/// </remarks>
	private sealed class WaitUntil : IWaitUntil
	{
		/// <inheritdoc />
		public Task<bool> UntilAsync(IContainer container)
		{
			return UntilAsync((container as MsSqlContainer)!);
		}

		/// <inheritdoc cref="IWaitUntil.UntilAsync" />
		private static async Task<bool> UntilAsync(MsSqlContainer container)
		{
			var sqlCmdFilePath = await container.GetSqlCmdFilePathAsync()
				.ConfigureAwait(false);

			var execResult = await container.ExecAsync(new[] { sqlCmdFilePath, "-C", "-b", "-r", "1", "-d", DEFAULT_DATABASE, "-Q", "SELECT 1;" })
				.ConfigureAwait(false);

			return 0L.Equals(execResult.ExitCode);
		}
	}
}
