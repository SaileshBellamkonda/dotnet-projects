// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Extension methods for registering the NetTiller network device activities in DTFx.
/// </summary>
/// <remarks>
/// <para>
/// Registers <see cref="INetTillerCommandActivities"/>, <see cref="INetTillerConfigActivities"/>, and
/// <see cref="INetTillerFileActivities"/> implementations with the DI container and discovers their annotated activity
/// methods for the DTFx worker. Supports keyed and non-keyed registration for multi-domain scenarios: a keyed
/// registration determines which set of configured credentials an orchestration reaches, since the runtime activity name
/// is prefixed with the service key.
/// </para>
/// <para>
/// The registration also performs the Core registration for the same key, so a host that only calls this method has a working <see cref="INetTillerClient"/>;
/// a host that already called <c>AddNetTiller</c> for the same key (for example, for ASP.NET endpoints) shares its gate and
/// credential domain without duplicate registrations. It registers no output parser: the host chooses how command output is parsed, with a template engine
/// (<c>UseTextExtractTemplates</c>) or with its own parser (<c>UseOutputParser</c>), and a host that does neither fails to start, with fixed text. The check is registered for the credential domain with <c>ValidateOnStart</c>, so it always runs when a host starts, whatever <c>validateOptionsOnStart</c> says (that argument is about the options of NetTiller only); a service provider that is built without a host never runs it. The check asks whether a parser is registered and resolves none, so a template provider that cannot be created fails at its first use and not at the start. Bind
/// <see cref="NetTillerOptions"/> and <see cref="NetTillerActivityOptions"/> under the same name as the service key, or let the overload that
/// takes a configuration section name (<c>configurationSectionName:</c>) bind both from <c>&lt;section&gt;</c> and <c>&lt;section&gt;:Activities</c>.
/// </para>
/// <para>
/// It registers no driver either: the library alone knows the generic platform, so a host that registered no driver beyond the generic ones fails to start, with fixed text, and the host chooses the drivers it needs with the verbs of the drivers scope
/// (<c>ConfigureDrivers</c>: the <c>Add...Driver</c> verbs of the packages that supply them, or <c>AddDefaultDrivers</c>); the registration forces none of them. The check is registered once for the container, because the drivers are one set for every credential domain,
/// with <c>ValidateOnStart</c>, so it always runs when a host starts, and a service provider that is built without a host never runs it. It judges the driver registry that the container serves, so a registry that the application registered is judged as it is.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Register the activities for a specific credential domain (the host binds the options under the name "prod-core")
/// builder.AddNetTillerActivities("prod-core");
///
/// // Register the default (unkeyed) activities
/// builder.AddNetTillerActivities();
///
/// // Register the activities and bind NetTillerOptions from "NetTiller" and NetTillerActivityOptions from "NetTiller:Activities"
/// builder.AddNetTillerActivities(configurationSectionName: "NetTiller", serviceKey: "prod-core", validateOptionsOnStart: true);
/// </code>
/// </example>
/// <seealso cref="IDurableTaskWorkerBuilder"/>
/// <seealso cref="NetTillerActivityOptions"/>
/// <seealso cref="NetTillerOptions"/>
public static class NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the NetTiller command, configuration, and file activities with the DTFx worker builder.
	/// </summary>
	/// <param name="builder">The <see cref="IDurableTaskWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection, selecting a distinct <see cref="NetTillerOptions"/> and <see cref="NetTillerActivityOptions"/> credential domain. Blank means the default registration. The key holds no slash, because it is the prefix of the names of the activities of its domain.</param>
	/// <returns>The <see cref="IDurableTaskWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="serviceKey"/> contains a slash (<c>/</c>), which separates the segments of an activity name: the Core registration refuses the key before anything is registered.</exception>
	/// <remarks>
	/// <para>
	/// The activities of one service key are registered with the worker once for each service collection: a repeat of the call for the same key (a blank key counts as none) registers nothing, and calls for different keys register the activities
	/// of each. The engine does not refuse a name and version that is registered twice when it is registered, it refuses them when the worker is built, so a repeat that registered the activities again would fail the start of the host.
	/// </para>
	/// <para>
	/// This overload binds nothing: the host configures <see cref="NetTillerOptions"/> and <see cref="NetTillerActivityOptions"/> itself, under
	/// the name of <paramref name="serviceKey"/> (unnamed without one). A single string argument is the <paramref name="serviceKey"/>, never a
	/// configuration section; to bind the options from configuration use
	/// <see cref="AddNetTillerActivities(IDurableTaskWorkerBuilder, string, string?, bool)"/> and name its <c>configurationSectionName</c> argument.
	/// </para>
	/// <para>
	/// The Core registration made here is not returned, so it cannot be customized through this call. Customize it with a separate
	/// <c>services.AddNetTiller(...)</c> call (registrations of the same key are merged, and <c>ConfigureDrivers</c> customizations, for
	/// example a <c>LinuxDriver</c> with a <c>RunningConfigCommand</c>, apply to the one driver registry that every credential domain shares).
	/// The same separate call selects the session protocol of the credential domain: <c>UseSshProtocol</c> for SSH or <c>UseTelnetProtocol</c> for Telnet, which Core
	/// refuses unless its options allow it. Without a transport a device cannot be reached. The <see cref="ISecretsContributor"/> instances of the credential domain (the SSH protocol
	/// registers one for the secrets of its jump host, under the same key as the credential domain) also tell the activities which secrets to scrub from every returned text.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerActivities(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The Core registration for this key: TryAdd*, no configuration binding (the host binds the options). The named arguments
		// matter: AddNetTiller has an overload taking a configuration section name, and a null literal would be ambiguous.
		_ = builder.Services.AddNetTiller(configure: null, serviceKey: serviceKey);

		// The activities need a parser, and the host chooses it: a template engine or its own parser. The check is validated when a host starts, whatever validateOptionsOnStart says.
		OutputParserRequirement.Add(builder.Services, serviceKey);

		// The activities need a driver beyond the generic ones, and the host chooses it with a verb of the drivers scope. The check is for the container and is validated when a host starts, whatever validateOptionsOnStart says.
		DriverRequirement.Add(builder.Services);

		NetTillerActivityRegistration.AddActivityServices(builder.Services, serviceKey);

		// The activity interfaces of the worker, one line each, are in the registration table.
		return NetTillerActivityRegistration.AddWorkerActivities(builder, serviceKey);
	}

	/// <summary>
	/// Registers the NetTiller command, configuration, and file activities and binds their options from a configuration section.
	/// </summary>
	/// <param name="builder">The <see cref="IDurableTaskWorkerBuilder"/> instance to configure.</param>
	/// <param name="configurationSectionName">The configuration section of <see cref="NetTillerOptions"/>, for example <c>NetTiller</c>; <see cref="NetTillerActivityOptions"/> binds from its <c>Activities</c> child, for example <c>NetTiller:Activities</c>.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection. It is also the name of both options instances. Blank means the default registration. The key holds no slash, because it is the prefix of the names of the activities of its domain.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, an invalid <see cref="NetTillerOptions"/> or <see cref="NetTillerActivityOptions"/> instance fails application start instead of the first use.</param>
	/// <returns>The <see cref="IDurableTaskWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="configurationSectionName"/> is <see langword="null"/> or blank, or <paramref name="serviceKey"/> contains a slash (<c>/</c>), which separates the segments of an activity name: the Core registration refuses the key before anything is registered.</exception>
	/// <remarks>
	/// <para>
	/// Does everything <see cref="AddNetTillerActivities(IDurableTaskWorkerBuilder, string?)"/> does, and binds the two option types under the
	/// name of <paramref name="serviceKey"/>: <see cref="NetTillerOptions"/> from <paramref name="configurationSectionName"/> (through the Core
	/// registration, exactly as <c>AddNetTiller(configurationSectionName, serviceKey, validateOptionsOnStart)</c> does) and
	/// <see cref="NetTillerActivityOptions"/> from <c>&lt;section&gt;:Activities</c>. The container must provide <c>IConfiguration</c>, which every ASP.NET
	/// Core and Generic Host application does. Start-up validation uses <c>ValidateOnStart</c> of <c>Microsoft.Extensions.Options</c>, so a host
	/// that runs it (the Generic Host does) fails to start with an <c>OptionsValidationException</c> listing every problem of the invalid
	/// options type, or, when both option types are invalid, an <see cref="AggregateException"/> that holds one such exception for each.
	/// </para>
	/// <para>
	/// A call with one string argument, <c>AddNetTillerActivities("NetTiller")</c>, binds to the <see cref="AddNetTillerActivities(IDurableTaskWorkerBuilder, string?)"/>
	/// overload and means <c>serviceKey: "NetTiller"</c>: name the argument (<c>configurationSectionName: "NetTiller"</c>) to bind a section. For a
	/// credential domain with a service key the section is usually <c>NetTiller:&lt;key&gt;</c>.
	/// </para>
	/// <para>
	/// The Core registration made here is not returned, so it cannot be customized through this call; see the remarks of the overload without a
	/// section name for how to customize it with a separate <c>AddNetTiller</c> call.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddNetTillerActivities(
		this IDurableTaskWorkerBuilder builder,
		string configurationSectionName,
		string? serviceKey = null,
		bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		// Core binds NetTillerOptions from the section (name == key) and validates it on start when asked; the activity registration below
		// finds it through TryAdd* and adds the client and the activities.
		builder.Services.AddNetTiller(configurationSectionName, key, validateOptionsOnStart);

		OptionsBuilder<NetTillerActivityOptions> activityOptions = key is null
			? builder.Services.AddOptions<NetTillerActivityOptions>()
			: builder.Services.AddOptions<NetTillerActivityOptions>(key);
		activityOptions.BindConfiguration($"{configurationSectionName}:Activities");
		if (validateOptionsOnStart)
		{
			activityOptions.ValidateOnStart();
		}

		// The named argument makes the overload without a section name the only applicable one.
		return builder.AddNetTillerActivities(serviceKey: key);
	}
}
