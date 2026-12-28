// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.CockroachDb;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
public sealed class CockroachDbBuilder : ContainerBuilder<CockroachDbBuilder, CockroachDbContainer, CockroachDbConfiguration>
{
	/// <summary>
	/// The image of the obsolete parameterless constructor.
	/// </summary>
	[Obsolete("This constant is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public const string CockroachDbImage = "cockroachdb/cockroach:latest-v23.1";

	/// <summary>
	/// The port that the server listens on for SQL connections in the container.
	/// </summary>
	public const ushort CockroachDbPort = 26257;

	/// <summary>
	/// The port that the server listens on for HTTP requests in the container.
	/// </summary>
	public const ushort CockroachDbRestPort = 8080;

	/// <summary>
	/// The database that is used when none is set.
	/// </summary>
	public const string DefaultDatabase = "defaultdb";

	/// <summary>
	/// The user that is used when none is set.
	/// </summary>
	public const string DefaultUsername = "root";

	/// <summary>
	/// The password that is used when none is set.
	/// </summary>
	public const string DefaultPassword = "";

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	[Obsolete("This parameterless constructor is obsolete and will be removed. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	[ExcludeFromCodeCoverage]
	public CockroachDbBuilder()
		: this(CockroachDbImage)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>cockroachdb/cockroach:latest-v23.1</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/cockroachdb/cockroach/tags" />.
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CockroachDbBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/cockroachdb/cockroach/tags" />.
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public CockroachDbBuilder(IImage image)
		: this(new CockroachDbConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CockroachDbBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private CockroachDbBuilder(CockroachDbConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override CockroachDbConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the CockroachDb database.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithDatabase(System.String)']/*" />
	/// </remarks>
	/// <param name="database">The CockroachDb database.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithDatabase(string database)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(database: database))
			.WithEnvironment("COCKROACH_DATABASE", database);
	}

	/// <summary>
	/// Sets the CockroachDb username.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithUsername(System.String)']/*" />
	/// </remarks>
	/// <param name="username">The CockroachDb username.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(username: username))
			.WithEnvironment("COCKROACH_USER", username);
	}

	/// <summary>
	/// Sets the CockroachDb password.
	/// </summary>
	/// <remarks>
	/// <include file="CockroachDbBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The CockroachDb password.</param>
	/// <returns>A configured instance of <see cref="CockroachDbBuilder" />.</returns>
	public CockroachDbBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(password: password))
			.WithEnvironment("COCKROACH_PASSWORD", password);
	}

	/// <inheritdoc />
	public override CockroachDbContainer Build()
	{
		Validate();
		return new CockroachDbContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Init()
	{
		// The entrypoint of the image asks the new server whether the database and the user exist. Its client gives up after
		// 15 seconds and the script takes that for "no": creating what already exists then fails, and the container exits. A
		// first start can take longer than that, so the client gets more time. The server is ready once it accepts SQL, which
		// is later than the moment its health endpoint answers.
		return base.Init()
			.WithPortBinding(CockroachDbPort, true)
			.WithPortBinding(CockroachDbRestPort, true)
			.WithDatabase(DefaultDatabase)
			.WithUsername(DefaultUsername)
			.WithPassword(DefaultPassword)
			.WithEnvironment("COCKROACH_CONNECT_TIMEOUT", "120")
			.WithCommand("start-single-node")
			.WithCommand("--insecure")
			.WithConnectionStringProvider(() => new CockroachDbConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/health?ready=1").ForPort(CockroachDbRestPort)));
	}

	/// <inheritdoc />
	protected override void Validate()
	{
		base.Validate();

		_ = Guard.Argument(DockerResourceConfiguration.Password, nameof(DockerResourceConfiguration.Password))
			.NotNull();
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new CockroachDbConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override CockroachDbBuilder Merge(CockroachDbConfiguration oldValue, CockroachDbConfiguration newValue)
	{
		return new CockroachDbBuilder(new CockroachDbConfiguration(oldValue, newValue));
	}
}
