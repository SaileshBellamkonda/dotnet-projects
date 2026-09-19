// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Builds the results and reads the options of the NetTiller health checks, so that every check treats a result, a failure status and an invalid option the same way.
/// </summary>
/// <remarks>
/// <para>
/// A result of a NetTiller check holds a fixed description and a data map of counts and durations in seconds: no host, no user, no credential, no device text, no exception. Nothing that a device or a caller
/// supplied reaches a result, because the checks read only the counters, and the counters hold numbers.
/// </para>
/// </remarks>
internal static class NetTillerHealthResult
{
	/// <summary>The description of a check whose options are not valid.</summary>
	internal const string INVALID_OPTIONS = "The health options are not valid.";

	/// <summary>Builds a result.</summary>
	/// <param name="context">The context of the check, whose registration decides what a failure is.</param>
	/// <param name="status">The grade; <see cref="HealthStatus.Unhealthy"/> becomes the failure status of the registration.</param>
	/// <param name="description">The fixed description.</param>
	/// <param name="data">The counts and durations.</param>
	/// <returns>The result, without an exception.</returns>
	internal static HealthCheckResult Of(HealthCheckContext context, HealthStatus status, string description, Dictionary<string, object> data) =>
		new(status == HealthStatus.Unhealthy ? context.Registration.FailureStatus : status, description, exception: null, data);

	/// <summary>Grades a count against two thresholds.</summary>
	/// <param name="count">The count.</param>
	/// <param name="degradedAt">The count at which the grade is degraded.</param>
	/// <param name="unhealthyAt">The count at which the grade is unhealthy.</param>
	/// <returns>The grade.</returns>
	internal static HealthStatus Grade(long count, long degradedAt, long unhealthyAt) =>
		count >= unhealthyAt ? HealthStatus.Unhealthy : count >= degradedAt ? HealthStatus.Degraded : HealthStatus.Healthy;

	/// <summary>Gets the most severe of two grades.</summary>
	/// <param name="first">One grade.</param>
	/// <param name="second">Another grade.</param>
	/// <returns>The one that is worse; <see cref="HealthStatus.Unhealthy"/> is worse than <see cref="HealthStatus.Degraded"/>, which is worse than <see cref="HealthStatus.Healthy"/>.</returns>
	internal static HealthStatus Worse(HealthStatus first, HealthStatus second) => first < second ? first : second;

	/// <summary>Reads the options of a check, or builds the result that says they are not valid.</summary>
	/// <param name="monitor">The options.</param>
	/// <param name="name">The name of the options.</param>
	/// <param name="context">The context of the check.</param>
	/// <param name="options">The options when they are valid.</param>
	/// <param name="invalid">The result of a check whose options are not valid.</param>
	/// <returns><see langword="true"/> when the options are valid.</returns>
	internal static bool TryGetOptions(IOptionsMonitor<NetTillerHealthOptions> monitor, string name, HealthCheckContext context, [NotNullWhen(true)] out NetTillerHealthOptions? options, out HealthCheckResult invalid)
	{
		try
		{
			options = monitor.Get(name);
			invalid = default;
			return true;
		}
		catch (OptionsValidationException)
		{
			options = null;
			invalid = Of(context, HealthStatus.Unhealthy, INVALID_OPTIONS, []);
			return false;
		}
	}
}
