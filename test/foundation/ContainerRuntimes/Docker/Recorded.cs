namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Reads the recorded output of the engine.
/// </summary>
internal static class Recorded
{
	public static string Text(string name)
		=> File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Docker", "Recorded", name));
}
