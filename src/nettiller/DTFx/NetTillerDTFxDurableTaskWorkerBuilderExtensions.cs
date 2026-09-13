// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Orchestrations;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Provides the extension that registers the NetTiller orchestrations with a Durable Task worker.
/// </summary>
/// <remarks>
/// <para>
/// The orchestrations reference the NetTiller activities only through their interfaces
/// (<see cref="INetTillerCommandActivities"/> and <see cref="INetTillerConfigActivities"/>). Register an implementation of
/// those activities on the same worker, for example with <c>AddNetTillerActivities</c> from <c>NetTiller.DTFx.Activities</c>, once
/// per credential domain (service key) that a <see cref="DeviceTargetV2.ServiceKey"/> can name.
/// </para>
/// <para>
/// The orchestrations are registered once for each service collection. The engine does not refuse a name and version that is registered twice when it is registered: it keeps both, and refuses them when the worker is built, which is the
/// start of the host, naming no package. A repeat of <see cref="AddNetTillerOrchestrations"/> therefore adds nothing.
/// </para>
/// </remarks>
public static class NetTillerDTFxDurableTaskWorkerBuilderExtensions
{
	private static readonly Type[] _orchestrationTypes =
	[
		typeof(DeviceWaitUntilReachableOrchestration),
		typeof(DeviceRunCommandsOrchestration),
		typeof(FleetRunCommandsOrchestration),
		typeof(ConfigBackupOrchestration),
		typeof(FleetBackupOrchestration),
		typeof(FleetScheduledBackupOrchestration),
		typeof(ConfigPushOrchestration),
		typeof(FleetPushOrchestration),
		typeof(PortDownOrchestration),
	];

	/// <summary>
	/// Registers every NetTiller orchestration (device wait, device and fleet command runs, configuration and fleet
	/// backup, scheduled backup, configuration and fleet push, and port-down diagnosis and remediation) with the worker.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>The orchestrations are registered once for each service collection: a second call registers nothing. The collection is marked only after the engine accepted the registration.</remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerOrchestrations(this IDurableTaskWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(OrchestrationsClaim)))
		{
			return builder;
		}

		foreach (Type orchestrationType in _orchestrationTypes)
		{
			builder.AddAnnotatedOrchestrationsFrom(orchestrationType);
		}

		builder.Services.AddSingleton(new OrchestrationsClaim());
		return builder;
	}

	// The claim of the built-in orchestrations in a service collection: the engine keeps every registration of a name and version, so the registration is made once.
	private sealed record OrchestrationsClaim;
}
