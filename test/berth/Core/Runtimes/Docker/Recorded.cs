#nullable enable

using System;
using System.IO;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Reads the recorded output of the engine.
/// </summary>
internal static class Recorded
{
	public static string Text(string name)
		=> File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Runtimes", "Docker", "Recorded", name));
}
