// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the health check of an RFC destination, with the ping replaced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapRfcHealthCheckTests
{
	/// <summary>
	/// Verifies that an answered ping is healthy.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the asynchronous test.</returns>
	[Fact]
	public async Task CheckHealthAsync_OnAnAnsweredPing_IsHealthy()
	{
		SapRfcHealthCheck check = new("ERP", static () => { }, new SapRfcLogonState());

		HealthCheckResult result = await check.CheckHealthAsync(Context(check), TestContext.Current.CancellationToken);

		Assert.Equal(HealthStatus.Healthy, result.Status);
	}

	/// <summary>
	/// Verifies that a failed ping has the failure status of the registration, is tried again, and keeps the message of NCo out of the description.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the asynchronous test.</returns>
	[Fact]
	public async Task CheckHealthAsync_OnAFailedPing_ReportsItAndTriesAgain()
	{
		int pings = 0;
		SapRfcHealthCheck check = new("ERP", () =>
		{
			pings++;
			throw new RfcInvalidStateException("host secret-host is down");
		}, new SapRfcLogonState());

		await check.CheckHealthAsync(Context(check), TestContext.Current.CancellationToken);
		HealthCheckResult result = await check.CheckHealthAsync(Context(check), TestContext.Current.CancellationToken);

		Assert.Equal(2, pings);
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.DoesNotContain("secret-host", result.Description, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a refused logon is not tried again, also by a later instance of the same registration.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the asynchronous test.</returns>
	[Fact]
	public async Task CheckHealthAsync_AfterARefusedLogon_DoesNotPingAgain()
	{
		int pings = 0;
		SapRfcLogonState logon = new();
		void Refuse()
		{
			pings++;
			throw new RfcLogonException("Name or password is incorrect");
		}

		SapRfcHealthCheck first = new("ERP", Refuse, logon);
		SapRfcHealthCheck second = new("ERP", Refuse, logon);

		await first.CheckHealthAsync(Context(first), TestContext.Current.CancellationToken);
		HealthCheckResult result = await second.CheckHealthAsync(Context(second), TestContext.Current.CancellationToken);

		Assert.Equal(1, pings);
		Assert.Equal(HealthStatus.Degraded, result.Status);
	}

	/// <summary>Builds the context of a registration whose failure status is <see cref="HealthStatus.Degraded"/>.</summary>
	/// <param name="check">The check.</param>
	/// <returns>The context.</returns>
	private static HealthCheckContext Context(IHealthCheck check) =>
		new() { Registration = new HealthCheckRegistration("sap", check, HealthStatus.Degraded, tags: null) };
}
