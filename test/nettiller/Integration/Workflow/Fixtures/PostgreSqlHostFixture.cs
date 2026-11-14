// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The base of the class fixtures that start one <see cref="WorkflowIntegrationHost"/> for a test class over the shared <see cref="NetTillerPostgreSqlFixture"/>, so the tests of a class
/// share one worker and no other class can see their workflows (the host has a hub of its own).
/// </summary>
/// <remarks>
/// <see cref="InitializeAsync"/> starts the host only when a PostgreSQL server can be used and never skips or fails itself: xunit reports a skip thrown by a class fixture as a
/// failure (a skip thrown by a test class's own <c>InitializeAsync</c> is reported as a skip). The skip (no Docker engine answers) or the failure (an engine answers but the
/// container cannot be used) is raised by <see cref="Host"/>, which a test reads, so the tests of a class end the way the engine says.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it, and the base it derives from, to be public.")]
public abstract class PostgreSqlHostFixture(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private PostgreSqlResolution? _resolution;

	private WorkflowIntegrationHost? _host;

	/// <summary>Gets the host; ends the calling test (skipped or failed) when no PostgreSQL server can be used.</summary>
	internal WorkflowIntegrationHost Host
	{
		get
		{
			if (_host is null)
			{
				_ = (_resolution ?? throw new InvalidOperationException("The fixture has not been initialized.")).Require();
				throw new InvalidOperationException("The PostgreSQL server is usable, but the host did not start.");
			}

			return _host;
		}
	}

	/// <summary>Gets the options the host is built with; <see langword="null"/> for the defaults.</summary>
	internal virtual WorkflowHostOptions? HostOptions => null;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_resolution = await postgres.ResolveAsync(TestContext.Current.CancellationToken);
		if (_resolution.DataSource is { } dataSource)
		{
			_host = await WorkflowIntegrationHost.StartAsync(dataSource, HostOptions, TestContext.Current.CancellationToken);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		GC.SuppressFinalize(this);
		if (_host is not null)
		{
			await _host.DisposeAsync();
		}
	}
}
