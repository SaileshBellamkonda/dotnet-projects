// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.PostgreSQL;

/// <summary>The settings of the PostgreSQL token store.</summary>
public sealed class PostgreSqlOAuth2TokenStoreOptions
{
	/// <summary>Gets or sets the prefix of every key of this host, which keeps hosts and environments that share a database apart.</summary>
	/// <remarks>Workers that share a refresh token use the same one.</remarks>
	public string Namespace { get; set; } = string.Empty;

	/// <summary>Gets or sets the secret reference of the key that tokens are encrypted with, 32 bytes written as base64.</summary>
	public string EncryptionKey { get; set; } = string.Empty;

	/// <summary>Gets or sets the secret reference of the key used before <see cref="EncryptionKey"/>, which is accepted for reading only.</summary>
	public string? PreviousEncryptionKey { get; set; }
}
