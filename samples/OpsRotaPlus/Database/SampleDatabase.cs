// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Builders;
using GoldBull.Berth.Modules.PostgreSql;

using Npgsql;

namespace GoldBull.OpsRotaPlus.Samples.Database;

/// <summary>The database a sample runs on: the configured one, or a PostgreSQL container the sample starts and removes.</summary>
public sealed class SampleDatabase : IAsyncDisposable
{
	private const string IMAGE = "postgres:16-alpine";

	private readonly IAsyncDisposable? _container;

	private SampleDatabase(string connectionString, IAsyncDisposable? container)
	{
		ConnectionString = connectionString;
		_container = container;
	}

	/// <summary>Gets the setting that names a database of one's own.</summary>
	/// <value>A configuration key.</value>
	public static string ConnectionStringKey => "Sample:PostgreSql:ConnectionString";

	/// <summary>Gets how to reach the database, credentials included.</summary>
	/// <value>An Npgsql connection string.</value>
	public string ConnectionString { get; }

	/// <summary>Gets whether the sample started the server, and so removes it and its data at the end.</summary>
	/// <value><see langword="true"/> for a container of the sample's own.</value>
	public bool IsContainer => _container is not null;

	/// <summary>Uses the given database, or starts a container when none is given. No script runs against a given database.</summary>
	/// <param name="connectionString">The database to use, or <see langword="null"/> or blank to start a container.</param>
	/// <param name="schemas">The schemas the sample needs, in the order their scripts are applied.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the database, which the caller disposes.</returns>
	/// <exception cref="SampleStartupException">No container engine answers and no connection string was given, or the given database cannot be used.</exception>
	public static async Task<SampleDatabase> OpenAsync(
		string? connectionString, IReadOnlyList<SampleSchema> schemas, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(schemas);

		if (!string.IsNullOrWhiteSpace(connectionString))
		{
			await VerifySchemaAsync(connectionString, schemas, cancellationToken).ConfigureAwait(false);
			return new SampleDatabase(connectionString, container: null);
		}

		try
		{
			return await StartContainerAsync(schemas, cancellationToken).ConfigureAwait(false);
		}
		catch (DockerUnavailableException exception)
		{
			throw new SampleStartupException(
				"The sample needs a PostgreSQL database. No container engine answers, so it cannot start one. "
				+ $"Either start a container engine (Docker or a compatible one), or set {ConnectionStringKey} to a database "
				+ "with the schema applied as docs/guide/database-setup.md says. "
				+ $"The engine said: {exception.Message}",
				exception);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;

	private static async Task<SampleDatabase> StartContainerAsync(IReadOnlyList<SampleSchema> schemas, CancellationToken cancellationToken)
	{
		PostgreSqlContainer container = new PostgreSqlBuilder(IMAGE).Build();
		try
		{
			await container.StartAsync(cancellationToken).ConfigureAwait(false);
			await ApplySchemaAsync(container.GetConnectionString(), schemas, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await container.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return new SampleDatabase(container.GetConnectionString(), container);
	}

	// A container's superuser: the scripts create their owner roles themselves, and no grant is needed after them.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The executed text is this repository's own schema scripts, copied beside the sample by the build; never user input.")]
	private static async Task ApplySchemaAsync(string connectionString, IReadOnlyList<SampleSchema> schemas, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			foreach (string script in schemas.SelectMany(ScriptsOf))
			{
				NpgsqlCommand command = new(await File.ReadAllTextAsync(script, cancellationToken).ConfigureAwait(false), connection);
				await using (command.ConfigureAwait(false))
				{
					await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	private static async Task VerifySchemaAsync(string connectionString, IReadOnlyList<SampleSchema> schemas, CancellationToken cancellationToken)
	{
		List<string> missing = [];
		try
		{
			NpgsqlConnection connection = new(connectionString);
			await using (connection.ConfigureAwait(false))
			{
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

				foreach (SampleSchema schema in schemas)
				{
					NpgsqlCommand command = new("SELECT to_regclass($1) IS NOT NULL", connection);
					await using (command.ConfigureAwait(false))
					{
						command.Parameters.AddWithValue(schema.Table);
						if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not true)
						{
							missing.Add(schema.Name);
						}
					}
				}
			}
		}
		catch (Exception exception) when (exception is NpgsqlException or ArgumentException)
		{
			// The driver's message names the server and the reason, never the password.
			throw new SampleStartupException($"The database of {ConnectionStringKey} cannot be used: {exception.Message}", exception);
		}

		if (missing.Count > 0)
		{
			throw new SampleStartupException(
				$"The database of {ConnectionStringKey} is missing the schema {string.Join(", ", missing)}. A sample runs no script "
				+ "against a database it is given: apply the scripts as docs/guide/database-setup.md says, or remove the setting to let "
				+ "the sample start a container.");
		}
	}

	private static IEnumerable<string> ScriptsOf(SampleSchema schema)
	{
		string folder = Path.Combine(AppContext.BaseDirectory, "database", schema.Name);
		string[] scripts =
		[
			.. Directory.GetFiles(folder, "*.pgsql")
				.OrderBy(static script => int.Parse(Path.GetFileName(script).Split('-')[0], CultureInfo.InvariantCulture)),
		];

		return scripts.Length > 0 ? scripts : throw new InvalidOperationException($"No schema script in '{folder}'.");
	}
}
