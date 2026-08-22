// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A pepper the PostgreSQL API key store verifies keys under, beside the one it stores new keys under.
/// </summary>
/// <seealso cref="PostgreSqlApiKeyStoreOptions.AcceptedPeppers"/>
public sealed class PostgreSqlApiKeyStorePepper
{
	/// <summary>Gets or sets the version the keys stored under this pepper carry.</summary>
	/// <value>A number of 1 or more.</value>
	public short Version { get; set; }

	/// <summary>Gets or sets the pepper.</summary>
	/// <value>At least 32 random bytes as standard base64.</value>
	public string? Value { get; set; }
}
