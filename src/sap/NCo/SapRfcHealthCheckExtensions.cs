// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Registers health checks of RFC destinations.
/// </summary>
public static class SapRfcHealthCheckExtensions
{
	/// <summary>
	/// Adds a health check that pings an RFC destination.
	/// </summary>
	/// <param name="builder">The health checks builder.</param>
	/// <param name="name">The name the check is reported under.</param>
	/// <param name="destinationName">The destination, as registered with <c>AddSapRfcDestinations</c>.</param>
	/// <param name="tags">The tags of the check.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/>, <paramref name="name"/> or <paramref name="destinationName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> or <paramref name="destinationName"/> is empty or white space.</exception>
	/// <remarks>
	/// <para>
	/// The ping blocks the thread until SAP answers or the connection attempt fails. After SAP refuses the logon, the check reports the failure without trying again until the
	/// application restarts, because repeated attempts can lock the account.
	/// </para>
	/// </remarks>
	public static IHealthChecksBuilder AddSapRfcHealthCheck(this IHealthChecksBuilder builder, string name, string destinationName, params string[] tags)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(destinationName);

		SapRfcLogonState logon = new();
		return builder.Add(new HealthCheckRegistration(
			name,
			provider =>
			{
				RfcDestination destination = provider.GetRequiredKeyedService<RfcDestination>(destinationName);
				return new SapRfcHealthCheck(destinationName, destination.Ping, logon);
			},
			failureStatus: null,
			tags));
	}
}
