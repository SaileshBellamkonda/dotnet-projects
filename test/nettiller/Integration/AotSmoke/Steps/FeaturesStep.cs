// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The feature catalog of the application: the features that the verbs of NetTiller and of the host recorded, by seam, key, scope, domain and owner, and the count of the findings that the
/// recording made. Nothing here depends on the traffic of the other steps, so the listing is the same wherever the step runs.
/// </summary>
internal static class FeaturesStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("features");
		FeatureCatalog catalog = host.Features;
		SmokeOutput.Catalog(catalog);

		SmokeOutput.Check("the default domain selected Telnet", catalog.Has(FeatureSeams.SESSION_PROTOCOL, "telnet", domain: null));
		SmokeOutput.Check("the domain lab selected Telnet", catalog.Has(FeatureSeams.SESSION_PROTOCOL, "telnet", SmokeHost.LAB_KEY));
		SmokeOutput.Check("the domain slot selected Telnet", catalog.Has(FeatureSeams.SESSION_PROTOCOL, "telnet", SmokeHost.SLOT_KEY));
		SmokeOutput.Check("the domain ssh selected SSH", catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh", SmokeHost.SSH_KEY));
		SmokeOutput.Check("the facilities of the host are in force for every domain", catalog.Has(FeatureSeams.MANAGEMENT_CAPABILITY, SmokeFacilityBuilderExtensions.FACILITIES_KEY, SmokeHost.LAB_KEY));
		SmokeOutput.Check("the recording made no problem", catalog.Findings.All(static finding => finding.Severity != FeatureSeverity.Problem));
		return Task.CompletedTask;
	}
}
