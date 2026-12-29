// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// Extension methods on the workflow worker builder that register the compliance steps and workflows.
/// </summary>
public static class ComplianceWorkflowStepsWorkerBuilderExtensions
{
	private const string PACK = "ManagementCompliance";

	private const string OWNER = "GoldBull.NetTiller.Management.Compliance";

	private const string NO_ARCHIVE = "The compliance steps need a configuration archive for their credential domain. Register one, for example with UseGitArchive.";

	/// <summary>Registers the compliance scan steps and workflows for a credential domain.</summary>
	/// <param name="builder">The workflow worker builder.</param>
	/// <param name="serviceKey">The key of the credential domain, or <see langword="null"/> (the default) for the domain without a key.</param>
	/// <param name="configure">Changes what the host allows the steps of the domain to do, or <see langword="null"/> to keep the defaults.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <remarks>
	/// The host registers the domain itself with <c>AddNetTiller</c>, with its drivers, its configuration archive, and the
	/// rule packs, sinks and inventory sources that it uses. The start of the host is refused when the domain has no
	/// archive store.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddNetTillerManagementComplianceSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null,
		Action<ComplianceStepOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<ComplianceStepOptions> options = builder.Services
			.AddOptions<ComplianceStepOptions>(serviceKey ?? Options.DefaultName)
			.Validate<IServiceProviderIsKeyedService>((_, registered) => registered.IsKeyedService(typeof(IConfigArchiveStore), serviceKey), NO_ARCHIVE)
			.ValidateOnStart();
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		builder.Services.TryAddSingleton(static provider => new ComplianceInventoryCache(provider.GetService<TimeProvider>() ?? TimeProvider.System));

		// A workflow is registered under its own name once, whatever domains the steps are registered for.
		return builder
			.AddContributedSteps<IComplianceSteps>(PACK, OWNER, serviceKey, static context => new ComplianceSteps(context))
			.AddContributedWorkflows(PACK, OWNER, typeof(ComplianceDeviceScanWorkflow), typeof(ComplianceFleetScanWorkflow), typeof(ComplianceFleetScheduledScanWorkflow));
	}
}
