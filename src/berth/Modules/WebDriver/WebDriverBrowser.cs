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
	/// Gets the Selenium standalone Chrome configuration.
	/// </summary>
	[Obsolete("This field is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public static readonly WebDriverBrowser Chrome = new WebDriverBrowser("selenium/standalone-chrome:110.0");

	/// <summary>
	/// Gets the Selenium standalone Firefox configuration.
	/// </summary>
	[Obsolete("This field is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public static readonly WebDriverBrowser Firefox = new WebDriverBrowser("selenium/standalone-firefox:110.0");

	/// <summary>
	/// Gets the Selenium standalone Edge configuration.
	/// </summary>
	[Obsolete("This field is obsolete and will be removed in the future. Use the constructor with the image parameter instead: https://github.com/testcontainers/testcontainers-dotnet/discussions/1470#discussioncomment-15185721.")]
	public static readonly WebDriverBrowser Edge = new WebDriverBrowser("selenium/standalone-edge:110.0");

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
