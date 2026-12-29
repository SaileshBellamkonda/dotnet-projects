// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.WebDriver;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
/// <remarks>
/// Find further information about the Selenium Grid image, including its configurations, here: https://github.com/SeleniumHQ/docker-selenium.
/// </remarks>
[PublicAPI]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class WebDriverBuilder : ContainerBuilder<WebDriverBuilder, WebDriverContainer, WebDriverConfiguration>
{
	/// <summary>
	/// The network alias of the WebDriver container.
	/// </summary>
	public const string WEB_DRIVER_NETWORK_ALIAS = "standalone-container";

	private const string FFMPEG_NETWORK_ALIAS = "ffmpeg-container";

	/// <summary>
	/// The default image of the recording container.
	/// </summary>
	public const string FFMPEG_IMAGE = "selenium/video:ffmpeg-4.3.1-20230306@sha256:c9432066e752971bd32ac15effa66393ac0bfc1c63d6635e5de0f3aa36fcefb4";

	/// <summary>
	/// The port of the WebDriver server in the container.
	/// </summary>
	public const ushort WEB_DRIVER_PORT = 4444;

	/// <summary>
	/// The port of the VNC server in the container.
	/// </summary>
	public const ushort VNC_SERVER_PORT = 5900;

	/// <summary>
	/// The path of the video in the recording container.
	/// </summary>
	public static readonly string VideoFilePath = string.Join("/", string.Empty, "videos", "video.mp4");

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>selenium/standalone-chrome:110.0@sha256:67185e70f55740ebe1920b132169ad9904c3fd6115ade639e0fe231b1ec5d4f7</c>).
	/// </param>
	/// <remarks>
	/// Docker image tags for standalone Selenium browsers:
	/// <list type="bullet">
	///     <item>
	///         <description>
	///             Chrome: <see href="https://hub.docker.com/r/selenium/standalone-chrome/tags" />.
	///         </description>
	///     </item>
	///     <item>
	///         <description>
	///             Firefox: <see href="https://hub.docker.com/r/selenium/standalone-firefox/tags" />.
	///         </description>
	///     </item>
	///     <item>
	///         <description>
	///             Edge: <see href="https://hub.docker.com/r/selenium/standalone-edge/tags" />.
	///         </description>
	///     </item>
	/// </list>
	/// <include file="WebDriverBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public WebDriverBuilder(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// An <see cref="IImage" /> instance that specifies the Docker image to be used
	/// for the container builder configuration.
	/// </param>
	/// <remarks>
	/// Docker image tags for standalone Selenium browsers:
	/// <list type="bullet">
	///     <item>
	///         <description>
	///             Chrome: <see href="https://hub.docker.com/r/selenium/standalone-chrome/tags" />.
	///         </description>
	///     </item>
	///     <item>
	///         <description>
	///             Firefox: <see href="https://hub.docker.com/r/selenium/standalone-firefox/tags" />.
	///         </description>
	///     </item>
	///     <item>
	///         <description>
	///             Edge: <see href="https://hub.docker.com/r/selenium/standalone-edge/tags" />.
	///         </description>
	///     </item>
	/// </list>
	/// <include file="WebDriverBuilder.Generated.xml" path="doc/member[@name='ctor']/*" />
	/// </remarks>
	public WebDriverBuilder(IImage image)
		: this(new WebDriverConfiguration())
	{
		DockerResourceConfiguration = Init().WithImage(image).DockerResourceConfiguration;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBuilder" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	private WebDriverBuilder(WebDriverConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		DockerResourceConfiguration = resourceConfiguration;
	}

	/// <inheritdoc />
	protected override WebDriverConfiguration DockerResourceConfiguration { get; }

	/// <summary>
	/// Sets the Web Driver browser configuration.
	/// </summary>
	/// <remarks>
	/// https://www.selenium.dev/documentation/webdriver/browsers/
	/// </remarks>
	/// <param name="webDriverBrowser">The Web Driver browser configuration.</param>
	/// <returns>A configured instance of <see cref="WebDriverBuilder" />.</returns>
	public WebDriverBuilder WithBrowser(WebDriverBrowser webDriverBrowser)
	{
		return WithImage(webDriverBrowser.Image);
	}

	/// <summary>
	/// Overrides the Selenium Grid configurations with the TOML file.
	/// </summary>
	/// <remarks>
	/// https://www.selenium.dev/documentation/grid/configuration/toml_options/.
	/// </remarks>
	/// <param name="configTomlFilePath">The TOML file.</param>
	/// <returns>A configured instance of <see cref="WebDriverBuilder" />.</returns>
	public WebDriverBuilder WithConfigurationFromTomlFile(string configTomlFilePath)
	{
		return WithResourceMapping(new FileInfo(configTomlFilePath), new FileInfo("/opt/bin/config.toml"));
	}

	/// <summary>
	/// Enables the video recording.
	/// </summary>
	/// <param name="ffmpegImage">The FFmpeg image to use for recording.</param>
	/// <returns>A configured instance of <see cref="WebDriverBuilder" />.</returns>
	public WebDriverBuilder WithRecording(string ffmpegImage = FFMPEG_IMAGE)
	{
		return Merge(DockerResourceConfiguration, new WebDriverConfiguration(ffmpegImage: ffmpegImage));
	}

	/// <inheritdoc />
	public override WebDriverContainer Build()
	{
		Validate();

		// The network and the recording container are made here, so that they follow the complete configuration.
		var builder = DockerResourceConfiguration.Networks.Any() ? this : WithNetwork(CreateSidecarNetwork());

		if (builder.DockerResourceConfiguration.FFmpegImage is { } ffmpegImage)
		{
			var ffmpegContainer = builder.ConfigureSidecar(new ContainerBuilder(ffmpegImage))
				.WithNetwork(builder.DockerResourceConfiguration.Networks.Single())
				.WithNetworkAliases(FFMPEG_NETWORK_ALIAS)
				.WithEnvironment("FILE_NAME", Path.GetFileName(VideoFilePath))
				.WithEnvironment("DISPLAY_CONTAINER_NAME", WEB_DRIVER_NETWORK_ALIAS)
				.Build();

			builder = Merge(builder.DockerResourceConfiguration, new WebDriverConfiguration(ffmpegContainer: ffmpegContainer));
		}

		return new WebDriverContainer(builder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override WebDriverBuilder Init()
	{
		return base.Init()
			.WithNetworkAliases(WEB_DRIVER_NETWORK_ALIAS)
			.WithPortBinding(WEB_DRIVER_PORT, true)
			.WithPortBinding(VNC_SERVER_PORT, true)
			.WithConnectionStringProvider(() => new WebDriverConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/wd/hub/status").ForPort(WEB_DRIVER_PORT).ForResponseMessageMatching(IsGridReadyAsync)));
	}

	/// <inheritdoc />
	protected override WebDriverBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new WebDriverConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override WebDriverBuilder Clone(IContainerConfiguration resourceConfiguration)
	{
		return Merge(DockerResourceConfiguration, new WebDriverConfiguration(resourceConfiguration));
	}

	/// <inheritdoc />
	protected override WebDriverBuilder Merge(WebDriverConfiguration oldValue, WebDriverConfiguration newValue)
	{
		return new WebDriverBuilder(new WebDriverConfiguration(oldValue, newValue));
	}

	/// <summary>
	/// Determines whether the Selenium Grid is up and ready to receive requests.
	/// </summary>
	/// <remarks>
	/// https://github.com/SeleniumHQ/docker-selenium#waiting-for-the-grid-to-be-ready.
	/// </remarks>
	/// <param name="response">The HTTP response that contains the Selenium Grid information.</param>
	/// <returns>A value indicating whether the Selenium Grid is ready.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A response that cannot be read means that the grid is not ready yet.")]
	private static async Task<bool> IsGridReadyAsync(HttpResponseMessage response)
	{
		var jsonString = await response.Content.ReadAsStringAsync()
			.ConfigureAwait(false);

		try
		{
			return JsonDocument.Parse(jsonString)
				.RootElement
				.GetProperty("value")
				.GetProperty("ready")
				.GetBoolean();
		}
		catch
		{
			return false;
		}
	}
}
