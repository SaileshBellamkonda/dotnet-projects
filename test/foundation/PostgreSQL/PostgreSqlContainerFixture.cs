// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Starts one PostgreSQL 16 container per test collection, for the tests that need a real server. No schema script is applied.
/// </summary>
/// <remarks>
/// <para>
/// The fixture tells a skip from a failure: when no Docker engine answers (<see cref="DockerEngineProbe"/>), nothing is started and every test
/// that asks for the server skips with the reason. When an engine answers and the container cannot be started, the failure propagates and the
/// tests of the collection fail.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Test fixture consumed via xUnit's ICollectionFixture, which requires a public type.")]
public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
	private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(5);

	private PostgreSqlContainer? _container;

	private string? _skipReason;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new PostgreSqlBuilder("postgres:16-alpine").Build();
		using CancellationTokenSource limit = new(_startTimeout);
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
	}

	/// <summary>Gets the connection string of the server, or skips the calling test when no Docker engine answers.</summary>
	/// <returns>The connection string.</returns>
	internal string RequireConnectionString()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!.GetConnectionString();
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}
}
