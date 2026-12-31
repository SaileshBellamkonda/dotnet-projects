// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Oracle;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class OracleBuilder : ContainerBuilder<OracleBuilder, OracleContainer, OracleConfiguration>
{
	/// <summary>
	/// The port that the listener listens on in the container.
	/// </summary>
	public const ushort ORACLE_PORT = 1521;

	/// <summary>
	/// The user that is created when none is set.
	/// </summary>
	public const string DEFAULT_USERNAME = "oracle";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "oracle";

	/// <summary>
	/// Initializes a new instance of the <see cref="OracleBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>container-registry.oracle.com/database/free:23.26.4.0-lite-amd64@sha256:51836f712638fff7fd6d9cf8fe2d8cc91b3bd910aaad30292eb9c58935cbce5f</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://container-registry.oracle.com" />.
	/// <include file="OracleBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public OracleBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="OracleBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://container-registry.oracle.com" />.
	/// <include file="OracleBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public OracleBuilder(IImage image)
		: this(new OracleConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="OracleBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private OracleBuilder(OracleConfiguration resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	private const string READY_MESSAGE = "DATABASE IS READY TO USE!";

	/// <inheritdoc />
	protected override OracleConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Oracle database.
	/// </summary>
	/// <remarks>
	/// The database can only be set for Oracle 18 and onwards.
	/// <include file="OracleBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The Oracle database.</param>
	/// <returns>A configured instance of <see cref="OracleBuilder" />.</returns>
	public OracleBuilder WithDatabase(string database) => Merge(DockerResourceConfiguration, new OracleConfiguration(database: database));

	/// <summary>
	/// Sets the Oracle username.
	/// </summary>
	/// <remarks>
	/// <include file="OracleBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The Oracle username.</param>
	/// <returns>A configured instance of <see cref="OracleBuilder" />.</returns>
	public OracleBuilder WithUsername(string username) => Merge(DockerResourceConfiguration, new OracleConfiguration(username: username))
			.WithEnvironment("APP_USER", username);

	/// <summary>
	/// Sets the Oracle password.
	/// </summary>
	/// <remarks>
	/// <include file="OracleBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The Oracle password.</param>
	/// <returns>A configured instance of <see cref="OracleBuilder" />.</returns>
	public OracleBuilder WithPassword(string password) => Merge(DockerResourceConfiguration, new OracleConfiguration(password: password))
			.WithEnvironment("ORACLE_PWD", password)
			.WithEnvironment("ORACLE_PASSWORD", password)
			.WithEnvironment("APP_USER_PASSWORD", password);

	/// <inheritdoc />
	public override OracleContainer Build()
	{
		Validate();

		string defaultServiceName = GetDefaultServiceName();
		if (DockerResourceConfiguration.Database == null)
		{
			return new OracleContainer(WithDatabase(defaultServiceName).DockerResourceConfiguration);
		}

		if (DockerResourceConfiguration.Database != defaultServiceName)
		{
			return new OracleContainer(WithEnvironment("ORACLE_DATABASE", DockerResourceConfiguration.Database).DockerResourceConfiguration);
		}

		return new OracleContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override OracleBuilder Init() => base.Init()
			.WithLogMask(new Regex("""(?<=-SILENT [^/\s"]+/).*(?=@localhost:)""", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
			.WithPortBinding(ORACLE_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithConnectionStringProvider(() => new OracleConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(READY_MESSAGE))
			.WithStartupCallback(CreateApplicationUserAsync);

	/// <summary>
	/// Creates the configured user in the configured database, unless the image has done so or the user is an administrator.
	/// </summary>
	/// <remarks>
	/// Oracle's own images create no application user. The <c>gvenzl</c> images create it from <c>APP_USER</c>.
	/// </remarks>
	/// <param name="container">The container.</param>
	/// <param name="configuration">The container configuration.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the user exists.</returns>
	private static async Task CreateApplicationUserAsync(OracleContainer container, OracleConfiguration configuration, CancellationToken ct)
	{
		// Validate requires a user name and a password.
		string username = configuration.Username!;

		if ("system".Equals(username, StringComparison.OrdinalIgnoreCase) || "sys".Equals(username, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		// The startup callback runs before any wait strategy.
		foreach (WaitStrategy readiness in Wait.ForUnixContainer().UntilMessageIsLogged(READY_MESSAGE).Build())
		{
			await WaitStrategy.WaitUntilAsync(() => readiness.UntilAsync(container, ct), readiness.Interval, readiness.Timeout, readiness.Retries, ct)
				.ConfigureAwait(false);
		}

		string name = username.Replace("'", "''", StringComparison.Ordinal);
		string password = configuration.Password!.Replace("'", "''", StringComparison.Ordinal);

		// Oracle 18 and 21 have no CREATE USER IF NOT EXISTS.
		string script = $"""
			SET DEFINE OFF
			WHENEVER SQLERROR EXIT FAILURE
			ALTER SESSION SET CONTAINER = {configuration.Database};
			DECLARE
				user_count NUMBER;
			BEGIN
				SELECT COUNT(*) INTO user_count FROM dba_users WHERE username = UPPER('{name}');
				IF user_count = 0 THEN
					EXECUTE IMMEDIATE 'CREATE USER {name} IDENTIFIED BY "{password}"';
					EXECUTE IMMEDIATE 'GRANT CONNECT, RESOURCE, UNLIMITED TABLESPACE TO {name}';
				END IF;
			END;
			/
			EXIT
			""";

		const string scriptFilePath = "/tmp/berth-create-user.sql";

		await container.CopyAsync(Encoding.UTF8.GetBytes(script.ReplaceLineEndings("\n")), scriptFilePath, fileMode: Unix.FILE_MODE644, ct: ct)
			.ConfigureAwait(false);

		_ = await container.ExecAsync(["/bin/sh", "-c", "exit | sqlplus -SILENT / as sysdba @" + scriptFilePath], ct)
			.ThrowOnFailure()
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		const string message = "The image '{0}' does not support configuring the database. It is only supported on Oracle 18 and onwards.";

		base.Validate();

		static bool databaseConfigurationNotSupported(OracleConfiguration value) =>
			value.Database != null && value.Image.MatchVersion(v => v.Major < 18);

		_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Database))
			.ThrowIf(argument => databaseConfigurationNotSupported(argument.Value), argument => new NotSupportedException(string.Format(CultureInfo.InvariantCulture, message, argument.Value.Image.FullName)));

		_ = Guard.Argument(DockerResourceConfiguration.Username, nameof(DockerResourceConfiguration.Username))
			.NotNull()
			.NotEmpty();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull()
			.NotEmpty();
	}

	/// <inheritdoc />
	protected override OracleBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration) => Merge(DockerResourceConfiguration, new OracleConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override OracleBuilder Clone(IContainerConfiguration resourceConfiguration) => Merge(DockerResourceConfiguration, new OracleConfiguration(resourceConfiguration));

	/// <inheritdoc />
	protected override OracleBuilder Merge(OracleConfiguration oldValue, OracleConfiguration newValue) => new(new OracleConfiguration(oldValue, newValue));

	private string GetDefaultServiceName()
	{
		if (DockerResourceConfiguration.Image.MatchVersion(v => v.Major >= 23))
		{
			return "FREEPDB1";
		}

		if (DockerResourceConfiguration.Image.MatchVersion(v => v.Major > 11))
		{
			return "XEPDB1";
		}

		return "XE";
	}
}
