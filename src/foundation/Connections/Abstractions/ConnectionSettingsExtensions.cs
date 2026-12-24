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
	public static string GetRequired(this ConnectionDefinition connection, string key) => throw new NotImplementedException();

	/// <summary>Reads a setting that may be missing.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <returns>The value, or <see langword="null"/> when the setting is missing.</returns>
	public static string? GetOptional(this ConnectionDefinition connection, string key) => throw new NotImplementedException();

	/// <summary>Reads a setting that is <c>true</c> or <c>false</c>.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is neither.</exception>
	public static bool GetBoolean(this ConnectionDefinition connection, string key, bool defaultValue = false) => throw new NotImplementedException();

	/// <summary>Reads a whole number, written with the invariant culture.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is not a whole number.</exception>
	public static int GetInt32(this ConnectionDefinition connection, string key, int defaultValue = 0) => throw new NotImplementedException();

	/// <summary>Reads a time span, written with the invariant culture.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="defaultValue">The result when the setting is missing.</param>
	/// <returns>The value.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value is not a time span.</exception>
	public static TimeSpan GetTimeSpan(this ConnectionDefinition connection, string key, TimeSpan defaultValue = default) => throw new NotImplementedException();

	/// <summary>Reads a list, whose items stand under the key followed by <c>:0</c>, <c>:1</c> and so on.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the list.</param>
	/// <returns>The items in the order of their numbers; empty when there are none.</returns>
	public static IReadOnlyList<string> GetList(this ConnectionDefinition connection, string key) => throw new NotImplementedException();
}
