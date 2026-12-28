// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>Starts one PostgreSQL container, without any schema script, for the tests of a class.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the server skips; with one, a failure to start fails the tests.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class PostgreSqlServerFixture : IAsyncLifetime
{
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
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Gets the connection string of the server, password included, or skips the calling test when no Docker engine answers.</summary>
	internal string RequireConnectionString()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!.GetConnectionString();
	}
}
