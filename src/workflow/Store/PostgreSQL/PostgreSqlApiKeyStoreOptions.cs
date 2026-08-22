// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Configuration options for the PostgreSQL <see cref="IWorkflowApiKeyStore"/>: the peppers API keys are verified under.
/// </summary>
/// <remarks>
/// <para>
/// A pepper is a secret of the application, not of the database: the store keeps an HMAC-SHA3-256 of a key under it, so
/// that whoever can only write to the database cannot register a key that works. Take it from a secret source (an
/// environment variable, a mounted secret, a key vault), never from a settings file that is committed, and give every
/// instance of the application the same values.
/// </para>
/// <para>
/// A lost pepper cannot be recovered from the database, and every key issued under it stops validating.
/// </para>
/// </remarks>
public sealed class PostgreSqlApiKeyStoreOptions
{
	/// <summary>Gets or sets the pepper new keys are stored under. Required.</summary>
	/// <value>At least 32 random bytes as standard base64, for example the output of <c>openssl rand -base64 32</c>.</value>
	public string? Pepper { get; set; }

	/// <summary>Gets or sets the version of <see cref="Pepper"/>, stored with each new key.</summary>
	/// <value>A number of 1 or more. Defaults to 1.</value>
	public short PepperVersion { get; set; } = 1;

	/// <summary>Gets or sets the further peppers a presented key is also verified under, for a rotation.</summary>
	/// <value>At most three, each with a version of its own. Empty by default.</value>
	public IReadOnlyList<PostgreSqlApiKeyStorePepper> AcceptedPeppers { get; set; } = [];
}
