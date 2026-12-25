// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Builds the means to take the secrets of a connection out of a text.</summary>
public interface IConnectionRedactor
{
	/// <summary>Creates a redaction for a connection.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="sentRequest">The request that was sent, whose credentials are redacted too, or <see langword="null"/> when no HTTP request was sent.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The redaction.</returns>
	ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken);
}
