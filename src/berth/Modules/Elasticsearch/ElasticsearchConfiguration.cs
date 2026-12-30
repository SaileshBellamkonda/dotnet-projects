// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Elasticsearch;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class ElasticsearchConfiguration : ContainerConfiguration
{
	private const string FALSE_STRING = "false";

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchConfiguration" /> class.
	/// </summary>
	/// <param name="username">The Elasticsearch username.</param>
	/// <param name="password">The Elasticsearch password.</param>
	public ElasticsearchConfiguration(
		string? username = null,
		string? password = null)
	{
		// The builder always fills these; only a partial configuration lacks them until it is merged.
		Username = username!;
		Password = password!;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ElasticsearchConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ElasticsearchConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public ElasticsearchConfiguration(ElasticsearchConfiguration resourceConfiguration)
		: this(new ElasticsearchConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="ElasticsearchConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	public ElasticsearchConfiguration(ElasticsearchConfiguration oldValue, ElasticsearchConfiguration newValue)
		: base(oldValue, newValue)
	{
		ArgumentNullException.ThrowIfNull(oldValue);
		ArgumentNullException.ThrowIfNull(newValue);

		Username = BuildConfiguration.Combine(oldValue.Username, newValue.Username);
		Password = BuildConfiguration.Combine(oldValue.Password, newValue.Password);
	}

	/// <summary>
	/// Gets the Elasticsearch username.
	/// </summary>
	public string Username { get; } = null!;

	/// <summary>
	/// Gets the Elasticsearch password.
	/// </summary>
	public string Password { get; } = null!;

	/// <summary>
	/// Gets a value indicating whether TLS is enabled or not.
	/// </summary>
	public bool TlsEnabled
	{
		get
		{
			bool hasSecurityEnabled = Environments
				.TryGetValue("xpack.security.enabled", out string? securityEnabled);

			bool hasHttpSslEnabled = Environments
				.TryGetValue("xpack.security.http.ssl.enabled", out string? httpSslEnabled);

			bool httpsDisabled =
				hasSecurityEnabled &&
				hasHttpSslEnabled &&
				FALSE_STRING.Equals(securityEnabled, StringComparison.OrdinalIgnoreCase) &&
				FALSE_STRING.Equals(httpSslEnabled, StringComparison.OrdinalIgnoreCase);

			return !httpsDisabled;
		}
	}

	/// <summary>
	/// Gets a value indicating whether the OTLP endpoint is enabled or not.
	/// </summary>
	/// <remarks>
	/// Elasticsearch 9.5 and later ship an OTLP endpoint that requires the built-in
	/// stack index templates.
	/// </remarks>
	public bool OtlpEnabled
	{
		get
		{
			bool hasStackTemplatesEnabled = Environments
				.TryGetValue("stack.templates.enabled", out string? stackTemplatesEnabled);

			bool stackTemplatesDisabled =
				hasStackTemplatesEnabled &&
				FALSE_STRING.Equals(stackTemplatesEnabled, StringComparison.OrdinalIgnoreCase);

			bool hasOtelDataRegistryEnabled = Environments
				.TryGetValue("xpack.otel_data.registry.enabled", out string? otelDataRegistryEnabled);

			bool otelDataRegistryDisabled =
				hasOtelDataRegistryEnabled &&
				FALSE_STRING.Equals(otelDataRegistryEnabled, StringComparison.OrdinalIgnoreCase);

			bool supportsOtlp =
				Image.MatchLatestOrNightly() ||
				Image.MatchVersion(v => v.Major > 9 || (v.Major == 9 && v.Minor >= 5));

			return supportsOtlp && !stackTemplatesDisabled && !otelDataRegistryDisabled;
		}
	}
}
