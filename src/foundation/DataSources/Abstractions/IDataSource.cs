// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>
/// Offers data to dashboards. Register an implementation as scoped, one per user, so that it reads with that user's
/// credential and no other.
/// </summary>
public interface IDataSource
{
	/// <summary>Gets the identifier that dashboard definitions name, such as <c>workflow</c>.</summary>
	/// <value>A short, stable identifier.</value>
	string Id { get; }

	/// <summary>Gets the name shown to users.</summary>
	/// <value>A display name.</value>
	string DisplayName { get; }

	/// <summary>Lists the scopes the current user can pick, such as task hubs.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the scopes; empty when the source has none or the user may see none.</returns>
	ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default);

	/// <summary>Gets the datasets the current user may use in a scope.</summary>
	/// <param name="scope">The identifier of the scope, or <see langword="null"/> for the source's default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the catalog. Its status says why it is empty when it could not be read.</returns>
	ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default);

	/// <summary>Runs one query.</summary>
	/// <param name="query">The query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result. A refusal or failure of the source is a status of the result, not an exception.</returns>
	ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default);
}
