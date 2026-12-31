namespace GoldBull.ContainerRuntimes.Windows;

/// <summary>
/// Names the image tag of the Windows base images that fits the host.
/// </summary>
/// <remarks>A container with process isolation needs an image that is not newer than the host.</remarks>
internal static class WindowsHostImage
{
	private const int SERVER2022_BUILD = 20348;

	private const int SERVER2025_BUILD = 26100;

	/// <summary>
	/// Gets the tag for a Windows build.
	/// </summary>
	/// <param name="version">The version of the host.</param>
	/// <returns><c>ltsc2025</c> or <c>ltsc2022</c>.</returns>
	/// <exception cref="NotSupportedException">Thrown when the host is older than Windows Server 2022.</exception>
	public static string TagFor(Version version)
	{
		ArgumentNullException.ThrowIfNull(version);

		return version.Build switch
		{
			>= SERVER2025_BUILD => "ltsc2025",
			>= SERVER2022_BUILD => "ltsc2022",
			_ => throw new NotSupportedException($"Windows build {version.Build} is older than {SERVER2022_BUILD}, the oldest with a supported base image."),
		};
	}
}
