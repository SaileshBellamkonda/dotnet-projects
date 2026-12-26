#nullable enable

using System;
using System.IO;

namespace GoldBull.Berth.Tests.Runtimes.Wslc;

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
		=> File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Runtimes", "Wslc", "Recorded", name));
}
