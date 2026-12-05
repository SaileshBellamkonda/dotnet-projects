// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Builders;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>A database server the demo started.</summary>
/// <param name="ConnectionString">How to reach its database, credentials included.</param>
/// <param name="Resource">What removes the server when disposed.</param>
internal sealed record DemoContainer(string ConnectionString, IAsyncDisposable Resource);

/// <summary>The two things choosing a database does to the outside world, so that the choice is testable without either.</summary>
/// <param name="StartContainerAsync">Starts a server and prepares its schema.</param>
/// <param name="VerifySchemaAsync">Checks that the database of a connection string has the schema.</param>
internal sealed record DemoDatabaseSeams(
	Func<CancellationToken, Task<DemoContainer>> StartContainerAsync,
	Func<string, CancellationToken, Task> VerifySchemaAsync)
{
	/// <summary>Gets the real thing: a PostgreSQL container, and a query against the given database.</summary>
	public static DemoDatabaseSeams PostgreSql { get; } = new(DemoPostgreSql.StartContainerAsync, DemoPostgreSql.VerifySchemaAsync);
}

/// <summary>The database the demo runs on: the one it was given, or a container of its own.</summary>
internal sealed class DemoDatabase : IAsyncDisposable
{
	private readonly IAsyncDisposable? _container;

	private DemoDatabase(string connectionString, IAsyncDisposable? container)
	{
		ConnectionString = connectionString;
		_container = container;
	}

	/// <summary>Gets how to reach the database, credentials included.</summary>
	public string ConnectionString { get; }

	/// <summary>Gets whether the demo started the server, and so removes it and its data at the end.</summary>
	public bool IsContainer => _container is not null;

	/// <summary>Uses the given database, or starts a container when none is given. There is no third way and no fallback.</summary>
	/// <param name="connectionString">The database to use, or <see langword="null"/> or blank to start a container.</param>
	/// <param name="seams">What starts a container and what checks a given database.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the database, which the caller disposes.</returns>
	/// <exception cref="DemoStartupException">No container engine answers and no connection string was given, or the given database cannot be used.</exception>
	public static async Task<DemoDatabase> OpenAsync(string? connectionString, DemoDatabaseSeams seams, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(seams);

		if (!string.IsNullOrWhiteSpace(connectionString))
		{
			await seams.VerifySchemaAsync(connectionString, cancellationToken).ConfigureAwait(false);
			return new DemoDatabase(connectionString, container: null);
		}

		try
		{
			DemoContainer container = await seams.StartContainerAsync(cancellationToken).ConfigureAwait(false);
			return new DemoDatabase(container.ConnectionString, container.Resource);
		}
		catch (DockerUnavailableException exception)
		{
			throw new DemoStartupException(
				"The workflow demo needs a PostgreSQL database. No container engine answers, so it cannot start one. "
				+ $"Either start a container engine (Docker or a compatible one), or set {DemoOptions.CONNECTION_STRING_KEY} to a database "
				+ "with the schema applied as docs/guide/database-setup.md says. "
				+ $"The engine said: {exception.Message}",
				exception);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
