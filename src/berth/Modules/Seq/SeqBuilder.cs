// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Seq;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SeqBuilder : ContainerBuilder<SeqBuilder, SeqContainer, SeqConfiguration>
{
	/// <summary>
	/// The image of the obsolete parameterless constructor.
	/// </summary>
	public const string SEQ_IMAGE = "datalust/seq:2025.2@sha256:868a12e93ec0b8c993767a7dd4cd6c8ebc441511c79e4cfac66c911f62d4db65";

	/// <summary>
	/// The port of the web interface and the HTTP API in the container.
	/// </summary>
	public const ushort SEQ_PORT = 80;

	/// <summary>
	/// Initializes a new instance of the <see cref="SeqBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>datalust/seq:2025.2@sha256:868a12e93ec0b8c993767a7dd4cd6c8ebc441511c79e4cfac66c911f62d4db65</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/datalust/seq" />.
	/// <include file="SeqBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public SeqBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SeqBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags available at <see href="https://hub.docker.com/r/datalust/seq" />.
	/// <include file="SeqBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public SeqBuilder(IImage image)
		: this(new SeqConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SeqBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private SeqBuilder(SeqConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override SeqConfiguration DockerResourceConfiguration { get; }

	/// <inheritdoc />
	protected override string AcceptLicenseAgreementEnvVar { get; } = "ACCEPT_EULA";

	/// <inheritdoc />
	protected override string AcceptLicenseAgreement { get; } = "Y";

	/// <inheritdoc />
	protected override string DeclineLicenseAgreement { get; } = "N";

	/// <summary>
	/// Accepts the license agreement.
	/// </summary>
	/// <remarks>
	/// When <paramref name="acceptLicenseAgreement" /> is set to <c>true</c>, the Seq <see href="https://datalust.co/doc/eula-current.pdf">license</see> is accepted.
	/// </remarks>
	/// <param name="acceptLicenseAgreement">A boolean value indicating whether the Seq license agreement is accepted.</param>
	/// <returns>A configured instance of <see cref="SeqBuilder" />.</returns>
	public override SeqBuilder WithAcceptLicenseAgreement(bool acceptLicenseAgreement)
	{
		var licenseAgreement = acceptLicenseAgreement ? AcceptLicenseAgreement : DeclineLicenseAgreement;
		return WithEnvironment(AcceptLicenseAgreementEnvVar, licenseAgreement);
	}

	/// <inheritdoc />
	public override SeqContainer Build()
	{
		Validate();
		ValidateLicenseAgreement();

		return new SeqContainer(DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override SeqBuilder Init()
	{
		return base.Init()
			.WithPortBinding(SEQ_PORT, true)
			.WithEnvironment("SEQ_FIRSTRUN_NOAUTHENTICATION", "true")
			.WithConnectionStringProvider(() => new SeqConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPort(SEQ_PORT).ForPath("/health")));
	}

	/// <inheritdoc />
	protected override SeqBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new SeqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override SeqBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new SeqConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override SeqBuilder Merge(SeqConfiguration oldValue, SeqConfiguration newValue)
	{
		return new SeqBuilder(new SeqConfiguration(oldValue, newValue));
	}
}
