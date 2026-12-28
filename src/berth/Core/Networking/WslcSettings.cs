#nullable enable

using System;
using System.IO;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Reads the settings of <c>wslc</c>, which the library never writes.
/// </summary>
internal static class WslcSettings
{
	private const string BindingKey = "defaultBindingAddress:";

	/// <summary>
	/// Gets the path of the settings file of the current user.
	/// </summary>
	public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wslc", "settings.yaml");

	/// <summary>
	/// Gets the address that <c>wslc</c> publishes ports on when a command names none.
	/// </summary>
	/// <param name="path">The settings file.</param>
	/// <returns>The address as written, or <see langword="null" /> when the file sets none or cannot be read.</returns>
	public static string? ReadDefaultBindingAddress(string path)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		try
		{
			foreach (string line in File.ReadLines(path))
			{
				// A commented line starts with '#' and so does not start with the key.
				string text = line.Trim();

				if (text.StartsWith(BindingKey, StringComparison.Ordinal))
				{
					string value = text[BindingKey.Length..].Split('#')[0].Trim().Trim('"', '\'');
					return value.Length > 0 ? value : null;
				}
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}

		return null;
	}
}
