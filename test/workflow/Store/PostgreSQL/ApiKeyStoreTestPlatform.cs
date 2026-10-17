// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Store;

/// <summary>
/// What every test that hosts or calls the PostgreSQL API key store shares: the test pepper, and the reason such a test is
/// skipped on a platform without HMAC-SHA3-256.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Shared with the test projects that host the API with this store.")]
public static class ApiKeyStoreTestPlatform
{
	/// <summary>The reason a test that needs HMAC-SHA3-256 is skipped.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "UPPER_SNAKE_CASE is this repository's form for a const; the type is public to cross test projects.")]
	public const string SKIP_REASON = "This platform provides no HMAC-SHA3-256, which the PostgreSQL API key store needs.";

	/// <summary>
	/// The pepper of the tests: the base64 of the ASCII text <c>0123456789abcdef0123456789abcdef</c>, low-entropy on purpose
	/// so that nobody takes it for a secret.
	/// </summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "UPPER_SNAKE_CASE is this repository's form for a const; the type is public to cross test projects.")]
	public const string TEST_PEPPER = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWY=";

	/// <summary>Builds a store, skipping the test first on a platform that cannot host one.</summary>
	/// <param name="dataSource">The data source of the store.</param>
	/// <param name="pepper">The pepper, or <see langword="null"/> for <see cref="TEST_PEPPER"/>.</param>
	/// <returns>The store.</returns>
	internal static PostgreSqlApiKeyStore CreateStore(NpgsqlDataSource dataSource, string? pepper = null)
		=> CreateStore(dataSource, new PostgreSqlApiKeyStoreOptions { Pepper = pepper ?? TEST_PEPPER });

	/// <summary>Builds a store with the given options, skipping the test first on a platform that cannot host one.</summary>
	/// <param name="dataSource">The data source of the store.</param>
	/// <param name="options">The options of the store.</param>
	/// <returns>The store.</returns>
	internal static PostgreSqlApiKeyStore CreateStore(NpgsqlDataSource dataSource, PostgreSqlApiKeyStoreOptions options)
	{
		// The skip comes first: the store's constructor throws where the platform has no HMAC-SHA3-256.
		Assert.SkipUnless(HMACSHA3_256.IsSupported, SKIP_REASON);
		return new PostgreSqlApiKeyStore(dataSource, options);
	}
}
