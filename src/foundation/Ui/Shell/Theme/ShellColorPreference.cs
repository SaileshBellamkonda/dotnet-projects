// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// The cookie in which earlier versions of the shell kept the colour mode. A server reads it while a browser has no
/// appearance of its own yet, so that nobody loses the mode they chose.
/// </summary>
internal static class ShellColorPreference
{
	/// <summary>
	/// The name of the cookie.
	/// </summary>
	public const string NAME = "ui-theme";

	/// <summary>
	/// Reads the chosen mode of a stored value. The value comes from the browser: anything the shell did not write counts
	/// as no choice.
	/// </summary>
	/// <param name="value">The stored value, or <see langword="null"/> for none.</param>
	/// <returns>The mode, or <see langword="null"/> for no choice.</returns>
	public static ShellColorMode? ReadMode(string? value) => value switch
	{
		"system.light" or "system.dark" => ShellColorMode.System,
		"light.light" => ShellColorMode.Light,
		"dark.dark" => ShellColorMode.Dark,
		_ => null,
	};
}
