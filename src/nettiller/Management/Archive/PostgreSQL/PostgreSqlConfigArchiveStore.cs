// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// Keeps the versions of device configurations in PostgreSQL, so that several worker processes share one archive.
/// </summary>
/// <remarks>
/// The database needs the scripts of <c>database/postgresql/core</c> and then of <c>database/postgresql/nettiller</c>.
/// </remarks>
public sealed class PostgreSqlConfigArchiveStore : IConfigArchiveStore
{
	/// <summary>Initializes a new instance of the <see cref="PostgreSqlConfigArchiveStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database. The caller owns it.</param>
	/// <param name="options">The archive options.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public PostgreSqlConfigArchiveStore(NpgsqlDataSource dataSource, ConfigArchiveOptions options)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ArgumentNullException.ThrowIfNull(options);

		DataSource = dataSource;
		MaxTextChars = options.MaxTextChars;
	}

	/// <summary>Gets the data source.</summary>
	internal NpgsqlDataSource DataSource { get; }

	/// <summary>Gets the largest text that the store takes.</summary>
	internal int MaxTextChars { get; }

	/// <inheritdoc/>
	public Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
