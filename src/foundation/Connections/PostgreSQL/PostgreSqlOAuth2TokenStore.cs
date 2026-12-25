// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Keeps the tokens of OAuth2 clients in PostgreSQL. It does not read or write anything yet.</summary>
internal sealed class PostgreSqlOAuth2TokenStore : IOAuth2TokenStore
{
	/// <inheritdoc />
	public ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<OAuth2TokenState> UpdateAsync(
		string key,
		Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
