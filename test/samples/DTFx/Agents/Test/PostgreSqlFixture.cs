// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Npgsql;

using GoldBull.Berth.Modules.PostgreSql;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Starts a real PostgreSQL 16 container once for the test class that uses it and hands every test a database of its own on that server, so tests can never see each other's tables.
/// </summary>
/// <remarks>
/// <para>
/// The fixture tells a skip from a failure: when no Docker engine answers (<c>DockerEngineProbe</c>), nothing is started and every test that asks for a database skips with the reason.
/// When an engine answers and the container cannot be started, the failure propagates and the tests of the class fail.
/// </para>
/// <para>
/// On Rancher Desktop for WSL2 set <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> in the environment first; the test code never sets it.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit class-fixture type; the public test class that takes it as a constructor parameter forces it to be public.")]
public sealed class PostgreSqlFixture : IAsyncLifetime
{
	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<PostgreSqlContainer> _containerFactory;

	private PostgreSqlContainer? _container;

	private string? _skipReason;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlFixture"/> class that asks the real Docker engine and starts a real PostgreSQL container.</summary>
	public PostgreSqlFixture()
		: this(DockerEngineProbe.CheckAsync, static () => new PostgreSqlBuilder("postgres:16-alpine").Build())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlFixture"/> class with its engine probe and container supplied, so the skip and failure rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="containerFactory">Builds the container (it does not start it); asked only when an engine answers.</param>
	internal PostgreSqlFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<PostgreSqlContainer> containerFactory)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(containerFactory);

		_engineProbe = engineProbe;
		_containerFactory = containerFactory;
	}

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await _engineProbe(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = _containerFactory();
		await _container.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// The container exists only when InitializeAsync got that far; a failed start leaves nothing to dispose here.
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Creates a new, empty database on the server, or skips the calling test when no Docker engine answers.</summary>
	/// <param name="cancellationToken">A token that abandons the creation.</param>
	/// <returns>The connection string of the new database, credentials included.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The database name is a GUID generated here, never input, and a database name cannot be a statement parameter.")]
	internal async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		string adminConnectionString = _container!.GetConnectionString();
		string name = "agent_dtfx_" + Guid.NewGuid().ToString("N");

		NpgsqlConnection connection = new(adminConnectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand create = new($"CREATE DATABASE \"{name}\"", connection);
			await using (create.ConfigureAwait(false))
			{
				_ = await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = name }.ConnectionString;
	}
}
