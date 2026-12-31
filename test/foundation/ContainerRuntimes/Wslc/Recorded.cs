namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// Reads the recorded output of <c>wslc</c>.
/// </summary>
internal static class Recorded
{
	/// <summary>
	/// Reads one recording.
	/// </summary>
	/// <param name="name">The file name.</param>
	/// <returns>The text.</returns>
	public static string Text(string name)
		=> File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Wslc", "Recorded", name));
}
