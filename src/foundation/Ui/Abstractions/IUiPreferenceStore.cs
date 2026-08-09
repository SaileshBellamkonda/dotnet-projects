// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Keeps the preferences of the current user, such as a saved filter or whether a list refreshes itself.
/// </summary>
/// <remarks>
/// <para>
/// A store belongs to one user: it is a scoped service. The kit has a default that keeps the values in the browser, and a
/// host replaces it by registering its own.
/// </para>
/// <para>
/// A server that renders a page ahead cannot ask the browser anything. It reads the server-visible keys from the request
/// with <see cref="UiRequestPreferencesExtensions.GetPreference{T}(IUiRequestPreferences, UiPreferenceKey{T})"/>. That
/// method is how the store extends <see cref="IUiRequestPreferences"/>: the store does not inherit it, because it
/// answers for the browser and the other for one request.
/// </para>
/// <para>
/// Stored values are input from outside the application: a user or a script can change them. One that cannot be read as
/// the type of its key counts as not there.
/// </para>
/// <para>
/// A store that cannot reach where it keeps the values may throw. The appearance menu of the shell catches that and logs
/// it: after a failed read the page keeps the appearance it was rendered with, and after a failed write the choice holds
/// for that page only. Other components do not all catch it, and in an interactive server application an exception that
/// nothing catches ends the circuit of the user.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public interface IUiPreferenceStore
{
	/// <summary>
	/// The longest value of a server-visible key: the number of characters of its JSON once percent-encoded, as
	/// <see cref="Uri.EscapeDataString(string)"/> encodes it. It leaves room for the name and the attributes of the cookie
	/// within the 4096 bytes a browser keeps.
	/// </summary>
	public const int MAX_SERVER_VISIBLE_VALUE_LENGTH = 3072;

	/// <summary>
	/// Raised when a preference is set or removed, in this scope or elsewhere, such as in another tab.
	/// </summary>
	/// <remarks>
	/// A handler may be called outside the renderer, so a component updates itself through <c>InvokeAsync</c>.
	/// </remarks>
	event EventHandler<UiPreferenceChangedEventArgs>? Changed;

	/// <summary>
	/// Gets the value of a preference.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="key">The preference to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the value, or the default of <typeparamref name="T"/> when there is
	/// none that can be read.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Data that cannot be read as <typeparamref name="T"/> never makes it throw.
	/// </remarks>
	ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sets the value of a preference.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="key">The preference to set.</param>
	/// <param name="value">The value to keep.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the value is kept.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is server-visible and the value is longer than <see cref="MAX_SERVER_VISIBLE_VALUE_LENGTH"/>.
	/// Nothing is kept then.
	/// </exception>
	ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes a preference.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="key">The preference to remove.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the preference is gone.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default);
}
