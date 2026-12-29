// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MySql;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class MySqlBuilder : ContainerBuilder<MySqlBuilder, MySqlContainer, MySqlConfiguration>
{
	/// <summary>
	/// The port that the server listens on in the container.
	/// </summary>
	public const ushort MY_SQL_PORT = 3306;

	/// <summary>
	/// The database that is created when none is set.
	/// </summary>
	public const string DEFAULT_DATABASE = "test";

	/// <summary>
	/// The user that is created when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "mysql";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "mysql";

	/// <summary>
	/// Initializes a new instance of the <see cref="MySqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>mysql:8.0@sha256:7dcddc01f13bab2f15cde676d44d01f61fc9f99fe7785e86196dfc07d358ae2b</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/mysql/tags" />.
	/// <include file="MySqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MySqlBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MySqlBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/mysql/tags" />.
	/// <include file="MySqlBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MySqlBuilder(IImage image)
		: this(new MySqlConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MySqlBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private MySqlBuilder(MySqlConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override MySqlConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the MySql database.
	/// </summary>
	/// <remarks>
	/// <include file="MySqlBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The MySql database.</param>
	/// <returns>A configured instance of <see cref="MySqlBuilder" />.</returns>
	public MySqlBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new MySqlConfiguration(database: database))
			.WithEnvironment("MYSQL_DATABASE", database);
	}

	/// <summary>
	/// Sets the MySql username.
	/// </summary>
	/// <remarks>
	/// If <paramref name="username" /> is <c>root</c>, the builder sets
	/// <c>MYSQL_USER</c> to an empty value, because the image creates the
	/// root user itself.
	/// <include file="MySqlBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The MySql username.</param>
	/// <returns>A configured instance of <see cref="MySqlBuilder" />.</returns>
	public MySqlBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new MySqlConfiguration(username: username))
			.WithEnvironment("MYSQL_USER", "root".Equals(username, StringComparison.OrdinalIgnoreCase) ? string.Empty : username);
	}

	/// <summary>
	/// Sets the MySql password.
	/// </summary>
	/// <remarks>
	/// <include file="MySqlBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The MySql password.</param>
	/// <returns>A configured instance of <see cref="MySqlBuilder" />.</returns>
	public MySqlBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new MySqlConfiguration(password: password))
			.WithEnvironment("MYSQL_PASSWORD", password)
			.WithEnvironment("MYSQL_ROOT_PASSWORD", password);
	}

	/// <inheritdoc />
	public override MySqlContainer Build()
	{
		Validate();

		// By default, the base builder waits until the container is running. However, for MySql, a more advanced waiting strategy is necessary that requires access to the configured database, username and password.
		// If the user does not provide a custom waiting strategy, append the default MySql waiting strategy.
		var mySqlBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? this : WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil(DockerResourceConfiguration)));
		return new MySqlContainer(mySqlBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override MySqlBuilder Init()
	{
		return base.Init()
			.WithPortBinding(MY_SQL_PORT, true)
			.WithDatabase(DEFAULT_DATABASE)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new MySqlConnectionStringProvider())
			.WithStartupCallback((container, ct) => Task.WhenAll(container.CreateMySqlFilesDirectoryAsync(ct), container.WriteConfigurationFileAsync(ct)));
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
	protected override MySqlBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MySqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MySqlBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MySqlConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MySqlBuilder Merge(MySqlConfiguration oldValue, MySqlConfiguration newValue)
	{
		return new MySqlBuilder(new MySqlConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Waits until the <c>mysql</c> client runs <c>SELECT 1;</c> successfully.
	/// </summary>
	private sealed class WaitUntil : IWaitUntil
	{
		private readonly IList<string> _command;

		/// <summary>
		/// Initializes a new instance of the <see cref="WaitUntil" /> class.
		/// </summary>
		/// <param name="configuration">The container configuration.</param>
		public WaitUntil(MySqlConfiguration configuration)
		{
			_command = new List<string> { "mysql", configuration.Database, "--wait", "--silent", "--execute=SELECT 1;" };
		}

		/// <inheritdoc />
		public async Task<bool> UntilAsync(IContainer container)
		{
			var execResult = await container.ExecAsync(_command)
				.ConfigureAwait(false);

			return 0L.Equals(execResult.ExitCode);
		}
	}
}
