// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// Extension methods that add the NETCONF steps to a workflow worker.
/// </summary>
/// <remarks>
/// <para>Specification: none (GoldBull design); the steps follow RFC 6241 and RFC 7589 through the client of the protocol package.</para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller(configure).UseNetConfProtocol();
/// services.AddWorkflowWorker(worker =&gt; worker.AddNetTillerNetConfSteps());
/// </code>
/// </example>
public static class NetConfWorkflowStepsWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the steps of <see cref="INetConfSteps"/> for a credential domain.
	/// </summary>
	/// <param name="builder">The workflow worker builder.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain. It is also the prefix of the runtime step names.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Another package contributed steps under the pack name <c>NetConf</c>.</exception>
	/// <remarks>
	/// <para>The domain needs the protocol <c>netconf-tls</c> (<c>UseNetConfProtocol</c>): a host without it fails its start-up validation, whatever the order of the calls. A repeat for the same domain adds nothing.</para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddNetTillerNetConfSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The named arguments matter: AddNetTiller has an overload that takes a configuration section name, and a null literal would be ambiguous.
		_ = builder.Services
			.AddNetTiller(configure: null, serviceKey: serviceKey)
			.RequireFeature(FeatureSeams.MANAGEMENT_CAPABILITY, NetConfOptions.PROTOCOL_KEY);

		return builder.AddContributedSteps<INetConfSteps>(NetConfStepsNames.PACK, NetConfStepsNames.OWNER, serviceKey, static context => new NetConfSteps(context, ClientOf(context)));
	}

	// The client of the credential domain holds its account and certificates; the key that the host registered the domain with selects it.
	private static INetConfClient ClientOf(DeviceStepContext context)
		=> context.ServiceKey is null ? context.Services.GetRequiredService<INetConfClient>() : context.Services.GetRequiredKeyedService<INetConfClient>(context.ServiceKey);
}
