// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Connections;

/// <summary>An access token of a connection. Its text form holds the expiry only, so that logging it shows no token.</summary>
/// <param name="Value">The token.</param>
/// <param name="ExpiresAt">When the token stops working, or <see langword="null"/> when that is not known.</param>
public sealed record ConnectionAccessToken(string Value, DateTimeOffset? ExpiresAt)
{
	// The generated text form would print the token.
	private bool PrintMembers(StringBuilder builder)
	{
		_ = builder.Append("ExpiresAt = ").Append(ExpiresAt);
		return true;
	}
}
