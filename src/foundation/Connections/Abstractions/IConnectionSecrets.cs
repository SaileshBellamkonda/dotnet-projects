// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Reads setting values of a connection, following secret references.</summary>
public interface IConnectionSecrets
{
	/// <summary>Reads one value.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="cancellationToken">A token that cancels the lookup.</param>
	/// <returns>The value, or <see langword="null"/> when the connection has no such setting.</returns>
	/// <exception cref="ConnectionException">
	/// Thrown with <see cref="ConnectionFailureReason.SecretUnavailable"/> when the setting is a broken reference, one of an unknown scheme or one that resolves to
	/// nothing.
	/// </exception>
	ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken);

	/// <summary>Reads a value that can be in rotation: the setting <c>X</c> and, when set, the setting <c>PreviousX</c>.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the current setting.</param>
	/// <param name="cancellationToken">A token that cancels the lookup.</param>
	/// <returns>The current value first, then the previous one when set; empty when the connection has no such setting.</returns>
	/// <exception cref="ConnectionException">
	/// Thrown with <see cref="ConnectionFailureReason.SecretUnavailable"/> when a setting is a broken reference, one of an unknown scheme or one that resolves to
	/// nothing.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A verifier accepts every returned value, so that both work during a rotation.
	/// </para>
	/// </remarks>
	ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken);
}
