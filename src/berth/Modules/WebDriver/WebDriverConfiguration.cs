// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.WebDriver;

/// <inheritdoc cref="ContainerConfiguration" />
[PublicAPI]
public sealed class WebDriverConfiguration : ContainerConfiguration
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverConfiguration" /> class.
	/// </summary>
	/// <param name="ffmpegContainer">The ffmpeg container.</param>
	/// <param name="ffmpegImage">The image of the container that records the video.</param>
	public WebDriverConfiguration(IContainer? ffmpegContainer = null, string? ffmpegImage = null)
	{
		FFmpegContainer = ffmpegContainer;
		FFmpegImage = ffmpegImage;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public WebDriverConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public WebDriverConfiguration(IContainerConfiguration resourceConfiguration)
		: base(resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverConfiguration" /> class.
	/// </summary>
	/// <param name="resourceConfiguration">The Docker resource configuration.</param>
	public WebDriverConfiguration(WebDriverConfiguration resourceConfiguration)
		: this(new WebDriverConfiguration(), resourceConfiguration)
	{
		// Passes the configuration upwards to the base implementations to create an updated immutable copy.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverConfiguration" /> class.
	/// </summary>
	/// <param name="oldValue">The old Docker resource configuration.</param>
	/// <param name="newValue">The new Docker resource configuration.</param>
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "A guard would change the exception type of the copied code.")]
	public WebDriverConfiguration(WebDriverConfiguration oldValue, WebDriverConfiguration newValue)
		: base(oldValue, newValue)
	{
		FFmpegContainer = BuildConfiguration.Combine(oldValue.FFmpegContainer, newValue.FFmpegContainer);
		FFmpegImage = BuildConfiguration.Combine(oldValue.FFmpegImage, newValue.FFmpegImage);
	}

	/// <summary>
	/// Gets the FFmpeg container.
	/// </summary>
	public IContainer? FFmpegContainer { get; }

	/// <summary>
	/// Gets the image of the container that records the video, or <see langword="null" /> without recording.
	/// </summary>
	public string? FFmpegImage { get; }
}
