// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Mosquitto;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class MosquittoBuilder : ContainerBuilder<MosquittoBuilder, MosquittoContainer, MosquittoConfiguration>
{
	/// <summary>
	/// The port for MQTT in the container.
	/// </summary>
	public const ushort MQTT_PORT = 1883;

	/// <summary>
	/// The port for MQTT over TLS in the container.
	/// </summary>
	public const ushort MQTT_TLS_PORT = 8883;

	/// <summary>
	/// The port for MQTT over WebSockets in the container.
	/// </summary>
	public const ushort MQTT_WS_PORT = 8080;

	/// <summary>
	/// The port for MQTT over secure WebSockets in the container.
	/// </summary>
	public const ushort MQTT_WSS_PORT = 8081;

	/// <summary>
	/// The path of the server certificate in the container.
	/// </summary>
	public const string CERTIFICATE_FILE_PATH = "/etc/mosquitto/certs/server.crt";

	/// <summary>
	/// The path of the server key in the container.
	/// </summary>
	public const string CERTIFICATE_KEY_FILE_PATH = "/etc/mosquitto/certs/server.key";

	/// <summary>
	/// Initializes a new instance of the <see cref="MosquittoBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>eclipse-mosquitto:2.0</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/eclipse-mosquitto/tags" />.
	/// <include file="MosquittoBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MosquittoBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MosquittoBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/_/eclipse-mosquitto/tags" />.
	/// <include file="MosquittoBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public MosquittoBuilder(IImage image)
		: this(new MosquittoConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MosquittoBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public MosquittoBuilder(MosquittoConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override MosquittoConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the public certificate and private key to enable TLS.
	/// </summary>
	/// <param name="certificate">The public certificate in PEM format.</param>
	/// <param name="certificateKey">The private key associated with the certificate in PEM format.</param>
	/// <returns>A configured instance of <see cref="MosquittoBuilder" />.</returns>
	public MosquittoBuilder WithCertificate(string certificate, string certificateKey)
	{
		ArgumentNullException.ThrowIfNull(certificate);
		ArgumentNullException.ThrowIfNull(certificateKey);

		return Merge(DockerResourceConfiguration, new MosquittoConfiguration(certificate: certificate, certificateKey: certificateKey))
			.WithPortBinding(MQTT_TLS_PORT, true)
			.WithPortBinding(MQTT_WSS_PORT, true)
			.WithResourceMapping(Encoding.Default.GetBytes(certificate), FilePath.Of(CERTIFICATE_FILE_PATH))
			.WithResourceMapping(Encoding.Default.GetBytes(certificateKey), FilePath.Of(CERTIFICATE_KEY_FILE_PATH));
	}

	/// <inheritdoc />
	public override MosquittoContainer Build()
	{
		Validate();

		const string allowAnonymous = "allow_anonymous true";

		// Maybe we should move this into the startup callback.
		using var mosquittoConfig = new StringWriter();
		mosquittoConfig.NewLine = "\n";

		mosquittoConfig.WriteLine("per_listener_settings true");
		mosquittoConfig.WriteLine("log_dest stdout");
		mosquittoConfig.WriteLine("log_type information");

		mosquittoConfig.WriteLine();
		mosquittoConfig.WriteLine("persistence false");
		mosquittoConfig.WriteLine("persistence_location /mosquitto/data/");

		mosquittoConfig.WriteLine();
		mosquittoConfig.WriteLine("# MQTT, unencrypted, unauthenticated");
		mosquittoConfig.WriteLine($"listener {MQTT_PORT} 0.0.0.0");
		mosquittoConfig.WriteLine("protocol mqtt");
		mosquittoConfig.WriteLine(allowAnonymous);

		mosquittoConfig.WriteLine();
		mosquittoConfig.WriteLine("# MQTT over WebSockets, unencrypted, unauthenticated");
		mosquittoConfig.WriteLine($"listener {MQTT_WS_PORT} 0.0.0.0");
		mosquittoConfig.WriteLine("protocol websockets");
		mosquittoConfig.WriteLine(allowAnonymous);

		if (DockerResourceConfiguration.TlsEnabled)
		{
			mosquittoConfig.WriteLine();
			mosquittoConfig.WriteLine("# MQTT, encrypted, unauthenticated");
			mosquittoConfig.WriteLine($"listener {MQTT_TLS_PORT} 0.0.0.0");
			mosquittoConfig.WriteLine("protocol mqtt");
			mosquittoConfig.WriteLine(allowAnonymous);
			mosquittoConfig.WriteLine("tls_version tlsv1.2");
			mosquittoConfig.WriteLine($"certfile {CERTIFICATE_FILE_PATH}");
			mosquittoConfig.WriteLine($"keyfile {CERTIFICATE_KEY_FILE_PATH}");

			mosquittoConfig.WriteLine();
			mosquittoConfig.WriteLine("# MQTT over WebSockets, encrypted, unauthenticated");
			mosquittoConfig.WriteLine($"listener {MQTT_WSS_PORT} 0.0.0.0");
			mosquittoConfig.WriteLine("protocol websockets");
			mosquittoConfig.WriteLine(allowAnonymous);
			mosquittoConfig.WriteLine("tls_version tlsv1.2");
			mosquittoConfig.WriteLine($"certfile {CERTIFICATE_FILE_PATH}");
			mosquittoConfig.WriteLine($"keyfile {CERTIFICATE_KEY_FILE_PATH}");
		}

		var mosquittoBuilder = WithResourceMapping(Encoding.Default.GetBytes(mosquittoConfig.ToString()), FilePath.Of("/mosquitto/config/mosquitto.conf"));
		return new MosquittoContainer(mosquittoBuilder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override MosquittoBuilder Init()
	{
		return base.Init()
			.WithPortBinding(MQTT_PORT, true)
			.WithPortBinding(MQTT_WS_PORT, true)
			.WithConnectionStringProvider(() => new MosquittoConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("mosquitto.*running"));
	}

	/// <inheritdoc />
	protected override MosquittoBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MosquittoConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MosquittoBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new MosquittoConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override MosquittoBuilder Merge(MosquittoConfiguration oldValue, MosquittoConfiguration newValue)
	{
		return new MosquittoBuilder(new MosquittoConfiguration(oldValue, newValue));
	}
}
