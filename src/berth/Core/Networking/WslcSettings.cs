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

	private const string LoopbackKey = "hostLoopback:";

	// The name wslc gives the loopback address of the host unless its settings say otherwise.
	private const string DefaultHostName = "host.wslc.internal";

	/// <summary>
	/// Gets the path of the settings file of the current user.
	/// </summary>
	public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wslc", "settings.yaml");

	/// <summary>
	/// Gets the address that <c>wslc</c> publishes ports on when a command names none.
	/// </summary>
	/// <param name="path">The settings file.</param>
	/// <returns>The address as written, or <see langword="null" /> when the file sets none or cannot be read.</returns>
	public static string? ReadDefaultBindingAddress(string path) => ReadValue(path, BindingKey);

	/// <summary>
	/// Gets the name by which a <c>wslc</c> container reaches the loopback address of the host.
	/// </summary>
	/// <param name="path">The settings file.</param>
	/// <returns>The name, or <see langword="null" /> when the file turns it off or sets no host name.</returns>
	public static string? ReadHostLoopback(string path)
	{
		string name = ReadValue(path, LoopbackKey) is { } value && value != "default" ? value : DefaultHostName;

		// The name goes into the shell script of a stand-in.
		return name != "none" && Uri.CheckHostName(name) == UriHostNameType.Dns ? name : null;
	}

	private static string? ReadValue(string path, string key)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		try
		{
			foreach (string line in File.ReadLines(path))
			{
				// A commented line starts with '#' and so does not start with the key.
				string text = line.Trim();

				if (text.StartsWith(key, StringComparison.Ordinal))
				{
					string value = text[key.Length..].Split('#')[0].Trim().Trim('"', '\'');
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
