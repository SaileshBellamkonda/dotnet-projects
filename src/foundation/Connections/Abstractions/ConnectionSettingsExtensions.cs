// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>
/// The one reader of the settings of a connection, which step libraries use.
/// </summary>
/// <remarks>
/// A failure names the connection and the key and never the value, because a setting can be a secret.
/// </remarks>
public static class ConnectionSettingsExtensions
{
	/// <summary>Reads a setting that has to be there.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the setting is missing.</exception>
	public static string GetRequired(this ConnectionDefinition connection, string key)
	{
		return connection.GetOptional(key)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.");
	}

	/// <summary>Reads a setting that may be missing.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <returns>The value, or <see langword="null"/> when the setting is missing.</returns>
	public static string? GetOptional(this ConnectionDefinition connection, string key)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		return connection.Settings.TryGetValue(key, out string? value) ? value : null;
	}

	/// <summary>Reads a setting that is <c>true</c> or <c>false</c>.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is neither.</exception>
	public static bool GetBoolean(this ConnectionDefinition connection, string key, bool defaultValue = false)
	{
		string? value = connection.GetOptional(key);
		if (value is null)
		{
			return defaultValue;
		}

		return bool.TryParse(value, out bool result) ? result : throw Malformed(connection, key, "is neither true nor false");
	}

	/// <summary>Reads a whole number, written with the invariant culture.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is not a whole number.</exception>
	public static int GetInt32(this ConnectionDefinition connection, string key, int defaultValue = 0)
	{
		string? value = connection.GetOptional(key);
		if (value is null)
		{
			return defaultValue;
		}

		return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result) ? result : throw Malformed(connection, key, "is not a whole number");
	}

	/// <summary>Reads a time span, written with the invariant culture.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value. The form is that of <see cref="TimeSpan"/>, such as <c>00:00:30</c>; a number on its own counts days.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is not a time span.</exception>
	public static TimeSpan GetTimeSpan(this ConnectionDefinition connection, string key, TimeSpan defaultValue = default)
	{
		string? value = connection.GetOptional(key);
		if (value is null)
		{
			return defaultValue;
		}

		return TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out TimeSpan result) ? result : throw Malformed(connection, key, "is not a time span");
	}

	/// <summary>Reads a list, whose items stand under the key followed by <c>:0</c>, <c>:1</c> and so on.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the list.</param>
	/// <returns>The items in the order of their numbers; empty when there are none.</returns>
	public static IReadOnlyList<string> GetList(this ConnectionDefinition connection, string key)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		string prefix = key + ":";
		SortedDictionary<int, string> items = [];
		foreach (KeyValuePair<string, string> setting in connection.Settings)
		{
			if (setting.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& int.TryParse(setting.Key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
			{
				items[number] = setting.Value;
			}
		}

		return [.. items.Values];
	}

	// The value is left out: a secret can end up under the wrong key.
	private static InvalidOperationException Malformed(ConnectionDefinition connection, string key, string problem) =>
		new($"The setting '{key}' of the connection '{connection.Name}' {problem}.");
}
