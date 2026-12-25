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
	private const string PACK = "ManagementCompliance";

	private const string OWNER = "GoldBull.NetTiller.Management.Compliance";

	private const string NO_ARCHIVE = "The compliance activities need a configuration archive for their credential domain. Register one, for example with UseGitArchive.";

	/// <summary>Registers the compliance scan activities for a credential domain, and the scan orchestrations.</summary>
	/// <param name="builder">The Durable Task worker builder.</param>
	/// <param name="serviceKey">The key of the credential domain, or <see langword="null"/> (the default) for the domain without a key.</param>
	/// <param name="configure">Changes what the host allows the activities of the domain, or <see langword="null"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The domain needs a client, a configuration archive and inventory sources. A host without an archive store for the
	/// domain does not start. The activities are registered once for each domain, under its key. The orchestrations are
	/// registered once: they name the domain of each activity call themselves.
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerManagementComplianceActivities(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null,
		Action<ComplianceActivityOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<ComplianceActivityOptions> options = builder.Services
			.AddOptions<ComplianceActivityOptions>(serviceKey ?? Options.DefaultName)
			.Validate<IServiceProviderIsKeyedService>((_, registered) => registered.IsKeyedService(typeof(IConfigArchiveStore), serviceKey), NO_ARCHIVE)
			.ValidateOnStart();
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		builder.Services.TryAddSingleton(static provider => new ComplianceInventoryCache(provider.GetService<TimeProvider>() ?? TimeProvider.System));

		return builder
			.AddContributedActivities<IComplianceActivities>(PACK, OWNER, serviceKey, static context => new ComplianceActivities(context))
			.AddContributedOrchestrations(PACK, OWNER, typeof(ComplianceDeviceScanOrchestration), typeof(ComplianceFleetScanOrchestration), typeof(ComplianceFleetScheduledScanOrchestration));
	}
}
