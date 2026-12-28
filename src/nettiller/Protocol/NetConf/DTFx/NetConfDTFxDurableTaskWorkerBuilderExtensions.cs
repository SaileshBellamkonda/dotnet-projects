// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Registers the orchestrations of the NETCONF pack on a Durable Task worker.
/// </summary>
public static class NetConfDTFxDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the orchestrations of the NETCONF pack. A second call registers nothing.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The builder.</returns>
	/// <remarks>The orchestrations call the activities of the pack, which a worker registers with <c>AddNetTillerNetConfActivities</c>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IDurableTaskWorkerBuilder AddNetTillerNetConfOrchestrations(this IDurableTaskWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(OrchestrationsClaim)))
		{
			return builder;
		}

		builder.AddAnnotatedOrchestrationsFrom(typeof(ApplyWithVerificationOrchestration));
		builder.Services.AddSingleton(new OrchestrationsClaim());
		return builder;
	}

	// The engine keeps every registration of a name and version, so the registration is made once.
	private sealed record OrchestrationsClaim;
}
