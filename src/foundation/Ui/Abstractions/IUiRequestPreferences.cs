// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Reads the display preferences that the browser sent with the current request, such as the colour mode it keeps in a
/// cookie.
/// </summary>
/// <remarks>
/// <para>
/// A page that is rendered on the server cannot ask the browser anything, yet should look the way the user left it. The
/// host that sees the request implements this, so that a shell needs no access to the request itself.
/// </para>
/// <para>
/// The values come from the browser and are therefore untrusted input.
/// </para>
/// </remarks>
public interface IUiRequestPreferences
{
	/// <summary>
	/// Gets one preference.
	/// </summary>
	/// <param name="name">The name of the preference.</param>
	/// <returns>The value the browser sent, or <see langword="null"/> when it sent none or there is no request.</returns>
	string? GetPreference(string name);
}
