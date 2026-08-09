// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Reads typed preferences from the current request.
/// </summary>
/// <remarks>
/// <para>
/// This is how a server that renders a page ahead reads the server-visible keys of
/// <see cref="IUiPreferenceStore"/>, before it can ask the browser anything.
/// </para>
/// </remarks>
public static class UiRequestPreferencesExtensions
{
	/// <summary>
	/// Gets the value of a preference from the cookie of its key.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="preferences">The preferences of the current request.</param>
	/// <param name="key">The preference to read.</param>
	/// <returns>
	/// The value, or the default of <typeparamref name="T"/> when the request sent none that can be read.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="preferences"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A cookie is untrusted input: anyone can send any value of the right shape. Check a value against what the
	/// application allows before it decides anything or is rendered into a page.
	/// </para>
	/// </remarks>
	public static T? GetPreference<T>(this IUiRequestPreferences preferences, UiPreferenceKey<T> key)
	{
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(key);

		string? sent = preferences.GetPreference(key.CookieName);

		if (sent is null)
		{
			return default;
		}

		try
		{
			return JsonSerializer.Deserialize(sent, key.TypeInfo);
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException or FormatException or InvalidOperationException or OverflowException)
		{
			// Not only the reader refuses a value: a converter or a constructor of the type may too.
			return default;
		}
	}
}
