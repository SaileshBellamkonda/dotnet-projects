// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.WebDriver;

/// <summary>
/// Web Driver browser configuration.
/// </summary>
[PublicAPI]
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "The struct only carries the image of a browser; equality would add public members that the copied type does not have.")]
public readonly struct WebDriverBrowser
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBrowser" /> struct.
	/// </summary>
	/// <param name="image">The Selenium standalone Docker image.</param>
	public WebDriverBrowser(string image)
		: this(new DockerImage(image))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WebDriverBrowser" /> struct.
	/// </summary>
	/// <param name="image">The Selenium standalone Docker image.</param>
	public WebDriverBrowser(IImage image)
	{
		Image = image;
	}

	/// <summary>
	/// Gets the Selenium standalone Docker image.
	/// </summary>
	[JetBrains.Annotations.NotNull]
	public IImage Image { get; }
}
