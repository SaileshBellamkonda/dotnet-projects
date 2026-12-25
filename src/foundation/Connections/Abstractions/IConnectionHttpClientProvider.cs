// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Gives a step the HTTP client of a connection.</summary>
public interface IConnectionHttpClientProvider
{
	/// <summary>Gets the client of a connection that the step may use.</summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="stepName">The registered name of the step, a service key prefix included, or <see langword="null"/> when the caller has none.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The client, whose <see cref="HttpClient.BaseAddress"/> is the configured address unchanged.</returns>
	/// <exception cref="ConnectionException">Thrown when no connection has the name or the step may not use it.</exception>
	ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken);
}
