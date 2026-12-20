// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Sap.NCo.Diagnostics;

/// <summary>
/// Reports whether an RFC destination answers a ping.
/// </summary>
/// <param name="destinationName">The destination name, for the description.</param>
/// <param name="ping">The ping of the destination.</param>
/// <param name="logon">What the earlier checks learned about the logon; shared by all checks of one registration.</param>
internal sealed class SapRfcHealthCheck(string destinationName, Action ping, SapRfcLogonState logon) : IHealthCheck
{
	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		cancellationToken.ThrowIfCancellationRequested();

		return Task.FromResult(Check(context.Registration.FailureStatus));
	}

	// The messages of NCo name hosts and users, so no description repeats them.
	private HealthCheckResult Check(HealthStatus failureStatus)
	{
		// Every further attempt with the same password brings the SAP account closer to being locked.
		if (logon.IsRefused)
		{
			return new HealthCheckResult(failureStatus, $"SAP refused the logon of destination '{destinationName}' earlier, so it is not tried again until a restart.");
		}

		try
		{
			ping();
			return HealthCheckResult.Healthy();
		}
		catch (RfcLogonException exception)
		{
			logon.IsRefused = true;
			return new HealthCheckResult(failureStatus, $"SAP refused the logon of destination '{destinationName}'.", exception);
		}
		catch (RfcBaseException exception)
		{
			return new HealthCheckResult(failureStatus, $"SAP destination '{destinationName}' did not answer a ping ({exception.GetType().Name}).", exception);
		}
	}
}
