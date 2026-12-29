// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.WebDriver;

using System.Diagnostics.CodeAnalysis;

/// <inheritdoc cref="ContainerBuilder{TBuilderEntity, TContainerEntity, TConfigurationEntity}" />
/// <remarks>
/// Find further information about the Selenium Grid image, including its configurations, here: https://github.com/SeleniumHQ/docker-selenium.
/// </remarks>
[PublicAPI]
public sealed class WebDriverBuilder : ContainerBuilder<WebDriverBuilder, WebDriverContainer, WebDriverConfiguration>
{
	/// <summary>
	/// The network alias of the WebDriver container.
	/// </summary>
	public const string WebDriverNetworkAlias = "standalone-container";

	/// <summary>
	/// The network alias of the recording container.
	/// </summary>
	[Obsolete("This constant is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public const string FFmpegNetworkAlias = "ffmpeg-container";

	/// <summary>
	/// The default image of the recording container.
	/// </summary>
	public const string FFmpegImage = "selenium/video:ffmpeg-4.3.1-20230306";

	/// <summary>
	/// The port of the WebDriver server in the container.
	/// </summary>
	public const ushort WebDriverPort = 4444;

	/// <summary>
	/// The port of the VNC server in the container.
	/// </summary>
	public const ushort VncServerPort = 5900;

	/// <summary>
	/// The path of the video in the recording container.
	/// </summary>
	public static readonly string VideoFilePath = string.Join("/", string.Empty, "videos", "video.mp4");

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBuilder" /> class.
	/// </summary>
	[Obsolete("This parameterless constructor is obsolete and will be removed. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	[ExcludeFromCodeCoverage]
	public WebDriverBuilder()
		: this(WebDriverBrowser.Chrome.Image)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBuilder" /> class.
	/// </summary>
	/// <param name="image">
	/// The full Docker image name, including the image repository and tag
	/// (e.g., <c>selenium/standalone-chrome:110.0</c>).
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
	public WebDriverBuilder WithRecording(string ffmpegImage = FFmpegImage)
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
#pragma warning disable CS0618 // The copied code uses the obsolete member.
				.WithNetworkAliases(FFmpegNetworkAlias)
#pragma warning restore CS0618
				.WithEnvironment("FILE_NAME", Path.GetFileName(VideoFilePath))
				.WithEnvironment("DISPLAY_CONTAINER_NAME", WebDriverNetworkAlias)
				.Build();

			builder = Merge(builder.DockerResourceConfiguration, new WebDriverConfiguration(ffmpegContainer: ffmpegContainer));
		}

		return new WebDriverContainer(builder.DockerResourceConfiguration);
	}

	/// <inheritdoc />
	protected override WebDriverBuilder Init()
	{
		return base.Init()
#pragma warning disable CS0618 // The copied code uses the obsolete member.
			.WithBrowser(WebDriverBrowser.Chrome)
#pragma warning restore CS0618
			.WithNetworkAliases(WebDriverNetworkAlias)
			.WithPortBinding(WebDriverPort, true)
			.WithPortBinding(VncServerPort, true)
			.WithConnectionStringProvider(() => new WebDriverConnectionStringProvider())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
				request.ForPath("/wd/hub/status").ForPort(WebDriverPort).ForResponseMessageMatching(IsGridReadyAsync)));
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
