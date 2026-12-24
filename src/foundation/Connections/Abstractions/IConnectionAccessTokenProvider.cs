// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Gives the access token of a connection to a caller that sends no HTTP request, such as an IMAP client with XOAUTH2.</summary>
public interface IConnectionAccessTokenProvider
{
	/// <summary>Gets an access token.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="rejectedToken">The token that the service refused, so that it is not returned again, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The access token.</returns>
	ValueTask<ConnectionAccessToken> GetAsync(ConnectionDefinition connection, string? rejectedToken, CancellationToken cancellationToken);
}
