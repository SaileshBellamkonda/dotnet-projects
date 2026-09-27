// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// The verb that registers the activity of the sample pack with the Durable Task worker builder.
/// </summary>
/// <remarks>
/// <para>
/// A satellite adds one verb on the worker builder of the engine, and the verb does the three things that every satellite does: it makes sure that the credential domain exists (<c>AddNetTiller</c> with no configuration, which registers what is
/// missing and binds nothing), it states what the satellite needs from the pack core, and it registers the activity through the facade of <c>NetTiller.DTFx.Activities</c>, which checks the names, refuses a clash with another registration at the call and
/// registers the activity once.
/// </para>
/// </remarks>
public static class SampleDTFxActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the activity of the sample pack with the Durable Task worker builder, for a credential domain.
	/// </summary>
	/// <param name="builder">The Durable Task worker builder to configure.</param>
	/// <param name="serviceKey">The service key of the credential domain, which selects the options and the secrets that the activity runs with and prefixes its runtime name (<c>lab/Sample/Echo</c>); <see langword="null"/> for the default domain.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="serviceKey"/> contains a slash, is blank or is a word that first-party work reserves; nothing is registered with the engine.</exception>
	/// <exception cref="InvalidOperationException">Another package holds the pack <c>Sample</c>, or contributes an activity whose name derives the telemetry operation of <c>Sample/Echo</c>, or the name and version of the activity is already registered by the host or another package; the message names the package or says that it is the host.</exception>
	/// <remarks>
	/// <para>
	/// The activity reaches its device over the sample transport, so the verb states the requirement that the credential domain selected it (<c>UseSampleProtocol</c> on the builder of the same domain). The requirement is checked when the options are
	/// validated, so the order of the calls does not matter, and a host that validates the options at start (the Generic Host does) fails to start while the transport is missing. The verb does not select the transport itself: which
	/// device a domain reaches is the host's choice.
	/// </para>
	/// <para>
	/// The call is idempotent for one service collection and one service key. It binds no options: a host that wants the activity to run with limits of its own binds <c>NetTillerActivityOptions</c> for the same key,
	/// <c>services.AddOptions&lt;NetTillerActivityOptions&gt;(key).BindConfiguration("&lt;section&gt;:Activities")</c>, and until it does the defaults of the options apply, among them the permission for a request to name another host.
	/// </para>
	/// <para>
	/// Removing the satellite from a host strands the instances of orchestrations that are waiting for the activity: the engine cannot find it when it delivers the work again.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerSampleActivities(this IDurableTaskWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The named arguments matter: AddNetTiller has an overload that takes a configuration section name, and a null literal would be ambiguous.
		_ = builder.Services
			.AddNetTiller(configure: null, serviceKey: serviceKey)
			.RequireFeature(FeatureSeams.SESSION_PROTOCOL, SampleTransportFactory.TRANSPORT_NAME);

		return builder.AddContributedActivities<ISampleActivities>(SampleActivitiesNames.PACK, SampleActivitiesNames.OWNER, serviceKey, static context => new SampleActivities(context));
	}
}
