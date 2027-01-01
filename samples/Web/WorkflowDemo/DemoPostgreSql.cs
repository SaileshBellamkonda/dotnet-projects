// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Modules.PostgreSql;

using Npgsql;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>What the demo does with PostgreSQL itself.</summary>
internal static class DemoPostgreSql
{
	private const string IMAGE = "postgres:16-alpine";

	/// <summary>Gets the schema scripts, in the order they are applied; the build copies them beside the demo.</summary>
	/// <value>Every script of the <c>core</c>, <c>workflow</c> and <c>dashboards</c> folders, in that order, each folder by leading number.</value>
	/// <exception cref="InvalidOperationException">A schema folder holds no script.</exception>
	public static IReadOnlyList<string> SchemaScripts => [.. ScriptsOf("core"), .. ScriptsOf("workflow"), .. ScriptsOf("dashboards")];

	/// <summary>Starts a PostgreSQL container and applies the schema scripts to it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running container.</returns>
	/// <exception cref="DockerUnavailableException">No container engine answers.</exception>
	public static async Task<DemoContainer> StartContainerAsync(CancellationToken cancellationToken = default)
	{
		PostgreSqlContainer container = new PostgreSqlBuilder(IMAGE).Build();
		try
		{
			await container.StartAsync(cancellationToken).ConfigureAwait(false);
			await ApplySchemaAsync(container.GetConnectionString(), cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await container.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return new DemoContainer(container.GetConnectionString(), container);
	}

	/// <summary>Checks that a database the demo was given has the workflow schema.</summary>
	/// <param name="connectionString">The database to ask.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="DemoStartupException">The database cannot be asked, or the schema is missing.</exception>
	public static async Task VerifySchemaAsync(string connectionString, CancellationToken cancellationToken = default)
	{
		bool found;
		try
		{
			NpgsqlConnection connection = new(connectionString);
			await using (connection.ConfigureAwait(false))
			{
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

				NpgsqlCommand command = new("SELECT to_regclass('workflow.hubs') IS NOT NULL AND to_regclass('workflow.instances') IS NOT NULL", connection);
				await using (command.ConfigureAwait(false))
				{
					found = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
				}
			}
		}
		catch (Exception exception) when (exception is NpgsqlException or ArgumentException)
		{
			// The driver's message names the server and the reason, never the password.
			throw new DemoStartupException(
				$"The database of {DemoOptions.CONNECTION_STRING_KEY} cannot be used: {exception.Message}",
				exception);
		}

		if (!found)
		{
			throw new DemoStartupException(
				$"The database of {DemoOptions.CONNECTION_STRING_KEY} has no workflow schema. The demo runs no script against a database "
				+ "it is given: apply the schema as docs/guide/database-setup.md says, or remove the setting to let the demo start a container.");
		}
	}

	/// <summary>Applies the schema scripts to an empty database.</summary>
	/// <param name="connectionString">The database, reached as a superuser.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the schema is there.</returns>
	/// <remarks>A superuser's scripts create their owner role themselves, and no grant is needed after them.</remarks>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The executed text is this repository's own schema scripts, copied beside the demo by the build; never user input.")]
	public static async Task ApplySchemaAsync(string connectionString, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			foreach (string script in SchemaScripts)
			{
				NpgsqlCommand command = new(await File.ReadAllTextAsync(script, cancellationToken).ConfigureAwait(false), connection);
				await using (command.ConfigureAwait(false))
				{
					await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	private static string[] ScriptsOf(string schema)
	{
		string folder = Path.Combine(AppContext.BaseDirectory, "database", schema);
		string[] scripts =
		[
			.. Directory.GetFiles(folder, "*.pgsql")
				.OrderBy(static script => int.Parse(Path.GetFileName(script).Split('-')[0], CultureInfo.InvariantCulture)),
		];

		return scripts.Length > 0 ? scripts : throw new InvalidOperationException($"No schema script in '{folder}'.");
	}
}
