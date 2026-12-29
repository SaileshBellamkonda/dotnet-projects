// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// What an <see cref="IUiPreferenceStore"/> may also tell: whether the values it is given are kept beyond the scope.
/// </summary>
/// <remarks>
/// <para>
/// A store opts in by implementing it, and a caller that has to know asks the store it was given whether it does, with
/// <c>store is IUiPreferencePersistence persistence</c>. A store that does not implement it is taken to keep what
/// <see cref="IUiPreferenceStore.SetAsync{T}(UiPreferenceKey{T}, T, CancellationToken)"/> was given.
/// </para>
/// <para>
/// The default store of the kit implements it: a browser may block its storage, or have filled it up.
/// </para>
/// </remarks>
public interface IUiPreferencePersistence
{
	/// <summary>
	/// Tells whether what the store keeps can be reached.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the store knows that it cannot reach
	/// where it keeps the values, such as storage the browser blocks. Where the store cannot find out, it returns
	/// <see langword="true"/>. Storage that is full can still be read, so it is available.
	/// </returns>
	ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Sets the value of a preference and tells whether it was kept.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="key">The preference to set.</param>
	/// <param name="value">The value to keep.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the value was not kept beyond the
	/// scope. The store holds it for the scope all the same.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is server-visible and the value is longer than
	/// <see cref="IUiPreferenceStore.MAX_SERVER_VISIBLE_VALUE_LENGTH"/>. Nothing is kept then.
	/// </exception>
	ValueTask<bool> TrySetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default);
}
