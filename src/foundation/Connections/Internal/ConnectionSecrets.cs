// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Internal;

/// <summary>Reads setting values of a connection, following secret references.</summary>
internal sealed class ConnectionSecrets : IConnectionSecrets
{
	/// <inheritdoc />
	public ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) =>
		throw new NotImplementedException();
}
