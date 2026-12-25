// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// Extension methods on the Durable Task worker builder that register the compliance activities.
/// </summary>
public static class ComplianceDTFxActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>Registers the compliance scan activities and orchestrations for a credential domain.</summary>
	/// <param name="builder">The Durable Task worker builder.</param>
	/// <param name="serviceKey">The key of the credential domain, or <see langword="null"/> (the default) for the domain without a key.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IDurableTaskWorkerBuilder AddNetTillerManagementComplianceActivities(this IDurableTaskWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		throw new NotImplementedException();
	}
}
