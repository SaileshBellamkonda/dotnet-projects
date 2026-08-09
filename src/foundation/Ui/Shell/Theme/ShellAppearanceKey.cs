// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// Where the appearance of a user is kept in the preferences store.
/// </summary>
internal static class ShellAppearanceKey
{
	/// <summary>
	/// Gets the key. It is visible to the server, which renders the appearance into the page before the browser can be
	/// asked. The script <c>shell.appearance.js</c> writes the same name.
	/// </summary>
	public static UiPreferenceKey<ShellAppearance> Value { get; } =
		new("shell", "appearance", ShellAppearanceJsonContext.Default.ShellAppearance, serverVisible: true);

	/// <summary>
	/// Writes an appearance as it is stored.
	/// </summary>
	/// <param name="appearance">The appearance.</param>
	/// <returns>The JSON.</returns>
	public static string Write(ShellAppearance appearance) => JsonSerializer.Serialize(appearance, Value.TypeInfo);

	/// <summary>
	/// Reads the JSON of an appearance, whose values are not checked.
	/// </summary>
	/// <param name="json">The JSON, or <see langword="null"/>.</param>
	/// <returns>The appearance, or <see langword="null"/> when there is none to read.</returns>
	public static ShellAppearance? Read(string? json)
	{
		if (json is null)
		{
			return null;
		}

		try
		{
			return JsonSerializer.Deserialize(json, Value.TypeInfo);
		}
		catch (JsonException)
		{
			return null;
		}
	}
}
