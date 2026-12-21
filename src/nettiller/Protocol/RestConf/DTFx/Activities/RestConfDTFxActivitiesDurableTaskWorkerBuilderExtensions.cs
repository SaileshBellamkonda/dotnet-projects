// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The verb that registers the activities of the RESTCONF pack with the Durable Task worker builder.
/// </summary>
/// <remarks>
/// <para>
/// A satellite adds one verb on the worker builder of the engine, and the verb does the three things that every satellite does: it makes sure that the credential domain exists (<c>AddNetTiller</c> with no configuration, which registers what is
/// missing and binds nothing), it states what the satellite needs from the pack core, and it registers the activities through the facade of <c>NetTiller.DTFx.Activities</c>, which checks the names, refuses a clash with another package at the call and registers
/// the activities once.
/// </para>
/// </remarks>
public static class RestConfDTFxActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the activities of the RESTCONF pack with the Durable Task worker builder, for a credential domain.
	/// </summary>
	/// <param name="builder">The Durable Task worker builder to configure.</param>
	/// <param name="serviceKey">The service key of the credential domain, which selects the options, the secrets and the RESTCONF client that the activities run with and prefixes their runtime names (<c>lab/RestConf/Get</c>); <see langword="null"/> for the default domain.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="serviceKey"/> contains a slash, is blank or is a word that first-party work reserves; nothing is registered with the engine.</exception>
	/// <exception cref="InvalidOperationException">Another package holds the pack <c>RestConf</c>, or contributes an activity whose name derives the telemetry operation of one of the activities (<c>restconf.get</c> and so on); the message names both packages.</exception>
	/// <remarks>
	/// <para>
	/// The activities reach their device over the RESTCONF protocol, so the verb states the requirement that the credential domain selected it (<c>UseRestConfProtocol</c> on the builder of the same domain). The requirement is checked when the options are
	/// validated, so the order of the calls does not matter, and a host that validates the options at start (the Generic Host does) fails to start while the protocol is missing. The verb does not select the protocol itself: which device a domain reaches
	/// is the host's choice. A domain needs no session protocol (SSH, Telnet) for these activities.
	/// </para>
	/// <para>
	/// The call is idempotent for one service collection and one service key. It binds no options: a host that wants the activities to run with limits of its own binds <c>NetTillerActivityOptions</c> for the same key,
	/// <c>services.AddOptions&lt;NetTillerActivityOptions&gt;(key).BindConfiguration("&lt;section&gt;:Activities")</c>, and until it does the defaults of the options apply, among them the refusal of a request that names another host or port, and the largest answer
	/// of 65,536 characters (a read of a larger subtree fails with <c>OutputLimitExceeded</c> until the host raises <c>MaxOutputLength</c>).
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerRestConfActivities(this IDurableTaskWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The named arguments matter: AddNetTiller has an overload that takes a configuration section name, and a null literal would be ambiguous.
		_ = builder.Services
			.AddNetTiller(configure: null, serviceKey: serviceKey)
			.RequireFeature(FeatureSeams.MANAGEMENT_CAPABILITY, RestConfOptions.PROTOCOL_KEY);

		return builder.AddContributedActivities<IRestConfActivities>(RestConfActivitiesNames.PACK, RestConfActivitiesNames.OWNER, serviceKey, static context => new RestConfActivities(context, ClientOf(context)));
	}

	// The client of the credential domain holds its account and secrets; the key that the host registered the domain with selects it, the same way the client selects its own options.
	private static IRestConfClient ClientOf(DeviceActivityContext context)
		=> context.ServiceKey is null ? context.Services.GetRequiredService<IRestConfClient>() : context.Services.GetRequiredKeyedService<IRestConfClient>(context.ServiceKey);
}
