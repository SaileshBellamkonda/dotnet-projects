// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Elasticsearch;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class ElasticsearchBuilder : ContainerBuilder<ElasticsearchBuilder, ElasticsearchContainer, ElasticsearchConfiguration>
{
	/// <summary>
	/// The directory in the container that holds additional JVM options.
	/// </summary>
	public const string ELASTICSEARCH_VM_OPTIONS_DIRECTORY_PATH = "/usr/share/elasticsearch/config/jvm.options.d/";

	/// <summary>
	/// The name of the file that sets the default heap size.
	/// </summary>
	public const string ELASTICSEARCH_DEFAULT_MEMORY_VM_OPTION_FILE_NAME = "elasticsearch-default-memory-vm.options";

	/// <summary>
	/// The path in the container of the file that sets the default heap size.
	/// </summary>
	public const string ELASTICSEARCH_DEFAULT_MEMORY_VM_OPTION_FILE_PATH = ELASTICSEARCH_VM_OPTIONS_DIRECTORY_PATH + ELASTICSEARCH_DEFAULT_MEMORY_VM_OPTION_FILE_NAME;

	/// <summary>
	/// The path in the container of the certificate authority of the HTTP interface.
	/// </summary>
	public const string ELASTICSEARCH_HTTP_CA_CERTIFICATE_FILE_PATH = "/usr/share/elasticsearch/config/certs/http_ca.crt";

	/// <summary>
	/// The port that the server listens on for HTTP requests in the container.
	/// </summary>
	public const ushort ELASTICSEARCH_HTTPS_PORT = 9200;

	/// <summary>
	/// The port that the server listens on for the transport protocol in the container.
	/// </summary>
	public const ushort ELASTICSEARCH_TCP_PORT = 9300;

	/// <summary>
	/// The name of the built-in administrator.
	/// </summary>
	public const string DEFAULT_USERNAME = "elastic";

	/// <summary>
	/// The password that is set when none is set.
	/// </summary>
	public const string DEFAULT_PASSWORD = "elastic";

	private static readonly byte[] DefaultMemoryVmOption = Encoding.Default.GetBytes(string.Join("\n", "-Xms2147483648", "-Xmx2147483648"));

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>elasticsearch:8.6.1@sha256:6242ee491ce3bbdb60543ae31e095630da00a413fa7d3885966a0642734bb69d</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/elasticsearch/tags" />.
	/// <include file="ElasticsearchBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ElasticsearchBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchBuilder" /> class.
	/// </summary>
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/elasticsearch/tags" />.
	/// <include file="ElasticsearchBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public ElasticsearchBuilder(IImage image)
		: this(new ElasticsearchConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private ElasticsearchBuilder(ElasticsearchConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override ElasticsearchConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Elasticsearch password.
	/// </summary>
	/// <remarks>
	/// <include file="ElasticsearchBuilder.Generated.xml" path="doc/member[@name='WithPassword(System.String)']/*" />
	/// </remarks>
	/// <param name="password">The Elasticsearch password.</param>
	/// <returns>A configured instance of <see cref="ElasticsearchBuilder" />.</returns>
	public ElasticsearchBuilder WithPassword(string password)
	{
		return Merge(DockerResourceConfiguration, new ElasticsearchConfiguration(password: password))
			.WithEnvironment("ELASTIC_PASSWORD", password);
	}

	/// <inheritdoc />
	public override ElasticsearchContainer Build()
	{
		Validate();

		// By default, the base builder waits until the container is running. However, for Elasticsearch, a more advanced waiting strategy is necessary that requires access to the username and password.
		// If the user does not provide a custom waiting strategy, append the default Elasticsearch waiting strategy.
		var elasticsearchBuilder = DockerResourceConfiguration.WaitStrategies.Count() > 1 ? this : WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new WaitUntil(DockerResourceConfiguration)));
		return new ElasticsearchContainer(elasticsearchBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override ElasticsearchBuilder Init()
	{
		return base.Init()
			.WithPortBinding(ELASTICSEARCH_HTTPS_PORT, true)
			.WithPortBinding(ELASTICSEARCH_TCP_PORT, true)
			.WithUsername(DEFAULT_USERNAME)
			.WithPassword(DEFAULT_PASSWORD)
			.WithEnvironment("discovery.type", "single-node")
			.WithEnvironment("ingest.geoip.downloader.enabled", "false")
			.WithResourceMapping(DefaultMemoryVmOption, FilePath.Of(ELASTICSEARCH_DEFAULT_MEMORY_VM_OPTION_FILE_PATH))
			.WithConnectionStringProvider(() => new ElasticsearchConnectionStringProvider());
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
	protected override ElasticsearchBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ElasticsearchConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ElasticsearchBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new ElasticsearchConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override ElasticsearchBuilder Merge(ElasticsearchConfiguration oldValue, ElasticsearchConfiguration newValue)
	{
		return new ElasticsearchBuilder(new ElasticsearchConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Sets the Elasticsearch username.
	/// </summary>
	/// <remarks>
	/// The Docker image does not allow to configure the username.
	/// </remarks>
	/// <param name="username">The Elasticsearch username.</param>
	/// <returns>A configured instance of <see cref="ElasticsearchBuilder" />.</returns>
	private ElasticsearchBuilder WithUsername(string username)
	{
		return Merge(DockerResourceConfiguration, new ElasticsearchConfiguration(username: username));
	}

	/// <summary>
	/// Waits until the cluster health status is green or yellow, and the OTLP
	/// index templates are installed if OTLP is enabled.
	/// </summary>
	private sealed class WaitUntil : IWaitUntil
	{
		private static readonly string[] OtlpIndexTemplates = { "metrics-otel@template", "logs-otel@template", "traces-otel@template" };

		private readonly bool _tlsEnabled;

		private readonly bool _otlpEnabled;

		private readonly string _authToken;

		/// <summary>
		/// Initializes a new instance of the <see cref="WaitUntil" /> class.
		/// </summary>
		/// <param name="configuration">The container configuration.</param>
		public WaitUntil(ElasticsearchConfiguration configuration)
		{
			var username = configuration.Username;
			var password = configuration.Password;
			_tlsEnabled = configuration.TlsEnabled;
			_otlpEnabled = configuration.OtlpEnabled;
			_authToken = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join(":", username, password)));
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A response that cannot be read means that the node is not ready yet.")]
		private static async Task<bool> IsNodeReadyAsync(HttpResponseMessage response)
		{
			const StringComparison comparisonType = StringComparison.OrdinalIgnoreCase;

			// https://www.elastic.co/docs/api/doc/elasticsearch/operation/operation-cluster-health.
			var jsonString = await response.Content.ReadAsStringAsync()
				.ConfigureAwait(false);

			try
			{
				var status = JsonDocument.Parse(jsonString)
					.RootElement
					.GetProperty("status")
					.GetString();

				return "green".Equals(status, comparisonType) || "yellow".Equals(status, comparisonType);
			}
			catch
			{
				return false;
			}
		}

		/// <inheritdoc cref="IWaitUntil.UntilAsync" />
		public async Task<bool> UntilAsync(IContainer container)
		{
			using var httpMessageHandler = new HttpClientHandler();
			httpMessageHandler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;

			var nodeWaitStrategy = CreateHttpWaitStrategy(httpMessageHandler)
				.ForPath("/_cluster/health")
				.ForResponseMessageMatching(IsNodeReadyAsync);

			var isNodeReady = await nodeWaitStrategy
				.UntilAsync(container)
				.ConfigureAwait(false);

			if (!isNodeReady)
			{
				return false;
			}

			if (!_otlpEnabled)
			{
				return true;
			}

			// Elasticsearch reports a healthy cluster before it installs the built-in OTLP
			// index templates. Documents sent to the OTLP endpoint before are not indexed.
			var templateWaitStrategy = CreateHttpWaitStrategy(httpMessageHandler);

			foreach (var otlpIndexTemplate in OtlpIndexTemplates)
			{
				var isOtlpIndexTemplateInstalled = await templateWaitStrategy
					.ForPath("/_index_template/" + otlpIndexTemplate)
					.UntilAsync(container)
					.ConfigureAwait(false);

				if (!isOtlpIndexTemplateInstalled)
				{
					return false;
				}
			}

			return true;
		}

		private HttpWaitStrategy CreateHttpWaitStrategy(HttpMessageHandler httpMessageHandler)
		{
			return new HttpWaitStrategy()
				.UsingHttpMessageHandler(httpMessageHandler)
				.UsingTls(_tlsEnabled)
				.ForPort(ELASTICSEARCH_HTTPS_PORT)
				.WithHeader("Authorization", "Basic " + _authToken);
		}
	}
}
