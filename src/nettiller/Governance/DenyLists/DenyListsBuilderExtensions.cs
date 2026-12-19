// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Extension methods on the drivers scope that add the lists of dangerous commands of the device types to the drivers of a container, change the list of one device type and remove it.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <c>ConfigureDrivers</c>. A list (<see cref="DangerousCommandList"/>) is data that is attached to a platform, so it is recorded on the platform-data seam (<see cref="FeatureSeams.PLATFORM_DATA"/>) of the feature log
/// (<see cref="FeatureCatalog"/>) as any other extension of a platform is, under the key <c>extension.&lt;platform&gt;.dangerous-commands</c> and the owner of this package. The drivers belong to the whole container, not to a credential domain: a list applies to every
/// domain, whichever builder the verb was called from, and a call from a keyed builder is recorded as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>Device types.</b> A list belongs to the base device type of a platform, the key the registry holds it under (<c>cisco_ios</c>), and so to every request for it over every session protocol; a key with a protocol suffix (<c>cisco_ios_ssh</c>) is no key of the registry and has
/// no list. The device type is checked by the drivers scope, as the name of a platform of an extension is: its letter case and the white space around it do not matter, and an alias that the description of a platform declares stands for the platform; an alias that was added with <c>AddAlias</c> does not, and a list under it is a start-up problem (it fails closed), so a host uses the name of the platform.
/// </para>
/// <para>
/// <b>Attach if present.</b> The package refers to no driver, and a host may hold the drivers of one vendor only, so the lists that the library supplies (<see cref="AddDangerousCommandLists(IDriversBuilder)"/>) are attached to a platform only when a driver of the
/// container answers to it: a list for a device type that has no driver is held and left out without a problem, and the call order of the verbs of this package and the verbs that add or remove drivers does not decide whether a list is attached, as long as the drivers are
/// added before the registry is built. Removing a driver takes out its list with it, reported as information that names this package as the owner of the list, so a driver that is added again afterwards has no list until it is added again. A list that a host names
/// (<see cref="AddDangerousCommandLists(IDriversBuilder, string, DangerousCommandList)"/>) is not attached if present: a device type that no driver answers to when the registry is built is a start-up problem, as for any data that a host attaches to a platform, so that a
/// mistyped device type is seen and not a list that protects nothing.
/// </para>
/// <para>
/// <b>What is in force.</b> The first call of a verb that adds a list also registers two things that deny the commands that the list of the platform holds, and the options of the package, bound from the configuration section <c>NetTiller:Governance:DenyLists</c> and
/// validated when the host starts (see <see cref="DenyListsOptions"/>); all are registered once however often the verbs are called. A command policy (<see cref="ICommandPolicy"/>) refuses what the client is asked to send (a command, a batch, a configuration send, a
/// configuration read) before a connection is opened; it is asked in the order the policies were registered, where this package's first call was made. A session write gate (<see cref="ISessionWriteGate"/>) refuses what a session is about to write, for every path that reaches a
/// device: a caller-defined operation (<see cref="INetTillerClient.ExecuteAsync{T}"/>), a session that a caller holds, and the batch and configuration steps and activities of the product. Both answer with the reason code <c>deny-list.dangerous-command</c> and never quote the
/// text, and a denial of either is a denial (several gates are asked in registration order). There is no record of either in the feature log besides the lists.
/// </para>
/// <para>
/// <b>Typed operations.</b> An operation of an endpoint protocol has a name and no command line that a list could match, so the same call registers a second session write gate. It refuses, with the same reason code, an operation whose name a pattern of
/// <see cref="DeviceEndpointDescriptor.DangerousOperations"/> of its protocol matches, in the credential domain of the call. The patterns belong to the protocol package; this package ships none.
/// </para>
/// <para>
/// <b>What is not covered.</b> The text that the engine writes by itself (the login, the pager keys, the line that leaves a mode, the commands of a file transfer) is not judged, as for any gate. A session that was built by hand is governed only when its author sets
/// <see cref="DeviceConnectionOptions.WriteGate"/>, which the gate of this package, an internal type, cannot be handed to. A raw write that is split across calls is judged call by call, and what a list does not match as text (see <see cref="DangerousCommandList"/>) is not
/// refused by either. A raw write is not validated by the core, so a control character in it (a NUL, a backspace, Ctrl-U, an ESC editing sequence) is not matched, and a device or transport that discards or applies it can run a denied command; the commands, configuration lines and
/// configuration-read commands that the core validates cannot carry one, and the gate of the policy engine has the same limit. Neither can be removed by a host once a list was added: a host that does not want them leaves the lists out.
/// </para>
/// </remarks>
public static class DenyListsBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Governance.DenyLists";

	/// <summary>The configuration section the options of the lists are bound from.</summary>
	internal const string SECTION_PATH = "NetTiller:Governance:DenyLists";

	/// <summary>Adds the lists of dangerous commands that the library supplies to the drivers of the container.</summary>
	/// <param name="builder">The drivers scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> One list is added for each platform that the library knows commands for, attached if present (see the remarks of the class): a platform that has no driver in the container is skipped, with no problem and no start-up failure, and the call
	/// may come before or after the verbs that add the drivers. Calling it again changes nothing. A device type that already holds a different list, added by the host with the overload that takes a list or replaced with <see cref="UpdateDangerousCommandLists"/>, is a problem of the
	/// feature log for that device type, as it is for any extension of a platform, and the list that is held stays: to change a library list, add the library lists and then update that one list; a call of this verb after that update is a problem for that device type too, and the
	/// call that adds the library lists goes before the updates. A list that the host removed with <see cref="RemoveDangerousCommandLists"/> before this call is added again by it.
	/// </para>
	/// <para>
	/// The lists that no integration test checks against a device are marked <see cref="DangerousCommandList.Unverified"/>, and the library supplies no list for the generic platform and for FRR (see <see cref="DangerousCommandList"/>). The first call registers the command policy, the session write
	/// gates and the options of the package (see the remarks of the class).
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddDangerousCommandLists(this IDriversBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		foreach (KeyValuePair<string, DangerousCommandList> entry in DefaultLists.All)
		{
			DriverOperations.AddExtension(builder, OWNER, entry.Key, entry.Value, attachIfPresent: true);
		}

		RegisterRuntime(builder.Services);
		return builder;
	}

	/// <summary>Adds the list of dangerous commands of one device type to the drivers of the container.</summary>
	/// <param name="builder">The drivers scope.</param>
	/// <param name="deviceType">The device type: the name of the platform, or an alias that the description of the platform declares. The letter case and the white space around it do not matter. An alias that was added with <c>AddAlias</c> is a start-up problem here, so use the name of the platform.</param>
	/// <param name="list">The list.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="list"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is blank or is not a platform name (lower case letters, digits and underscores, starting with a letter, once the white space around it is cut and its letters are lower case), or <paramref name="list"/> does not validate (see
	/// <see cref="DangerousCommandList.Validate"/>); the message is fixed text, names the rule that is broken and never repeats the device type or a command.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The list is attached to the platform that a driver answers to when the registry is built, whichever call comes first, and a device type that no driver answers to then (a mistyped key) is a start-up problem, unlike the lists of
	/// <see cref="AddDangerousCommandLists(IDriversBuilder)"/>, which are attached if present. A list that is equal by content to the one held for the platform is no change and no problem; a different list is a problem of the feature log that is recorded for this package, and nothing
	/// is attached then: <see cref="UpdateDangerousCommandLists"/> replaces the list that is held. The first call registers the command policy, the session write gates and the options of the package.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddDangerousCommandLists(this IDriversBuilder builder, string deviceType, DangerousCommandList list)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(list);

		DriverOperations.AddExtension(builder, OWNER, deviceType, list);
		RegisterRuntime(builder.Services);
		return builder;
	}

	/// <summary>Replaces the list of dangerous commands of a device type.</summary>
	/// <param name="builder">The drivers scope.</param>
	/// <param name="deviceType">The device type: the name of the platform, or an alias that the description of the platform declares. The letter case and the white space around it do not matter. An alias that was added with <c>AddAlias</c> is not found (an update of it is a problem), so use the name of the platform.</param>
	/// <param name="list">The list that replaces the one that is held for the device type.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="list"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The arguments are refused for the reasons given for <see cref="AddDangerousCommandLists(IDriversBuilder, string, DangerousCommandList)"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The list may be one that this package added or one that another package or the description of the platform holds. A device type that has no list is a problem of the feature log that is recorded for this package, and nothing is attached,
	/// because an update changes a list and does not add one. A list that was added for a device type that has no driver is held, and is replaced. The list that is held keeps its owner.
	/// </para>
	/// </remarks>
	public static IDriversBuilder UpdateDangerousCommandLists(this IDriversBuilder builder, string deviceType, DangerousCommandList list)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(list);

		DriverOperations.UpdateExtension(builder, OWNER, deviceType, list);
		return builder;
	}

	/// <summary>Removes the list of dangerous commands of a device type, without touching the driver of the device type.</summary>
	/// <param name="builder">The drivers scope.</param>
	/// <param name="deviceType">The device type: the name of the platform, or an alias that the description of the platform declares. The letter case and the white space around it do not matter. An alias that was added with <c>AddAlias</c> is not found (a removal under it finds no list), so use the name of the platform.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is blank, or is not a platform name (see <see cref="AddDangerousCommandLists(IDriversBuilder, string, DangerousCommandList)"/>); the message is fixed text and does not repeat the value.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The list is removed whoever added it, as any package may remove a list, and the removal is recorded with this package as the actor. A list that was added for a device type that has no driver is removed too, so a driver that is added afterwards
	/// finds none. A device type that has no list is information that there was nothing to remove, never a problem. The driver, its aliases and the other data attached to it are not touched; the policy and the options stay registered, and a platform with no list is allowed.
	/// </para>
	/// <para>
	/// The removal acts on what the container holds when it is called: a call before the call that adds the list does not stop the list from being added later.
	/// </para>
	/// </remarks>
	public static IDriversBuilder RemoveDangerousCommandLists(this IDriversBuilder builder, string deviceType)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		DriverOperations.RemoveExtension(builder, OWNER, deviceType, DangerousCommandList.KEY);
		return builder;
	}

	/// <summary>Registers the command policy, the session write gates, the options of the lists, their binding to the configuration section, their validation when the host starts and their validators, once: a call that finds the validator of the options in the collection registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void RegisterRuntime(IServiceCollection services)
	{
		if (services.Any(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<DenyListsOptions>) && descriptor.ImplementationType == typeof(DenyListsOptionsValidator)))
		{
			return;
		}

		_ = services.AddOptions<DenyListsOptions>().BindConfiguration(SECTION_PATH).ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DenyListsOptions>, DenyListsOptionsValidator>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DenyListsOptions>, ListLimitsValidator>());
		services.AddSingleton<ICommandPolicy>(static provider => new DangerousCommandPolicy(provider.GetRequiredService<DeviceDriverRegistry>()));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<ISessionWriteGate, DangerousCommandWriteGate>(static provider => new DangerousCommandWriteGate(provider.GetRequiredService<DeviceDriverRegistry>())));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<ISessionWriteGate, DangerousOperationWriteGate>(static provider => new DangerousOperationWriteGate(provider)));
	}
}
