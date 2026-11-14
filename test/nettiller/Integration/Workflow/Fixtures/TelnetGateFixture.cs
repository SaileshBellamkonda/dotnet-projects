// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The host of the Telnet gate tests: a worker with a Telnet credential domain that is left switched off (its default). It runs
/// over the shared <see cref="NetTillerPostgreSqlFixture"/>, with a hub of its own.
/// </summary>
/// <remarks>
/// <see cref="InitializeAsync"/> starts the hosts only when a PostgreSQL server can be used and never skips or fails itself: xunit reports a skip thrown by a class fixture as a
/// failure (a skip thrown by a test is reported as a skip). The skip (no Docker engine answers) or the failure (an engine answers but the container cannot be used) is raised by the
/// host properties, which a test reads, so the tests of the class end the way the engine says.
/// </remarks>
/// <param name="postgres">The PostgreSQL server of the test assembly.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class TelnetGateFixture(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private PostgreSqlResolution? _resolution;

	private WorkflowIntegrationHost? _switchedOff;

	/// <summary>Gets the host with a Telnet credential domain that does not allow Telnet; ends the calling test (skipped or failed) when no PostgreSQL server can be used.</summary>
	internal WorkflowIntegrationHost SwitchedOff => Require(_switchedOff);

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_resolution = await postgres.ResolveAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (_resolution.DataSource is not { } dataSource)
		{
			return;
		}

		try
		{
			_switchedOff = await WorkflowIntegrationHost.StartAsync(dataSource, new WorkflowHostOptions { AddTelnetDomain = true }, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		WorkflowIntegrationHost? switchedOff = _switchedOff;
		_switchedOff = null;

		if (switchedOff is not null)
		{
			await switchedOff.DisposeAsync().ConfigureAwait(false);
		}
	}

	private WorkflowIntegrationHost Require(WorkflowIntegrationHost? host)
	{
		if (host is null)
		{
			_ = (_resolution ?? throw new InvalidOperationException("The fixture has not been initialized.")).Require();
			throw new InvalidOperationException("The PostgreSQL server is usable, but the host did not start.");
		}

		return host;
	}
}
