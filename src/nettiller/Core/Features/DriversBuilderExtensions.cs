// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The verbs of the drivers scope that NetTiller.Core defines: removing a driver or a group of drivers, and attaching data to a driver (aliases, file-transfer command sets, platform extensions and detection signatures).
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>, which runs at once, and each records itself in the feature
/// log (<see cref="FeatureCatalog"/>) under the owner of NetTiller.Core on the seam of the drivers or of the data attached to them. The verbs that add a particular driver or a group of them, for a vendor or for a set of
/// vendors, are extension methods on the same interface that the packages of those drivers define; the primitives they are written with are the members of <see cref="IDriversBuilder"/>.
/// </para>
/// <para>
/// <b>Scope.</b> The drivers and the data attached to them belong to the whole container: a call from the builder of a credential domain applies to every domain and is information that says so.
/// </para>
/// <para>
/// <b>Severities.</b> Adding a data item that is there with another value, or an item that another package added, is a problem and changes nothing; adding what is there already with the same value changes nothing, and so does
/// adding a driver again from the same package (information, never a problem). Removing what is not there is information; updating what is not there is a problem. An update of the value of a data item settles the problems that
/// were written for its key, because the host has chosen the value; the findings stay in the catalog. Removing a driver removes what hangs on it (<see cref="IDriversBuilder.Remove"/>).
/// </para>
/// <para>
/// <b>A registry the application registered.</b> A registry that the application registered is used as it is, so none of these verbs applies to it; the validation of the options reports the operations that were recorded.
/// </para>
/// </remarks>
public static class DriversBuilderExtensions
{
	/// <summary>Removes every driver of a group, and everything that is attached to them.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="group">The group, for example the vendor; compared ignoring case.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="group"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a valid name.</exception>
	/// <remarks>Every driver belongs to a group, the vendor that supplies it. The generic driver is protected and is never removed. See <see cref="IDriversBuilder.RemoveGroup"/>.</remarks>
	public static IDriversBuilder RemoveGroup(this IDriversBuilder drivers, string group)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.RemoveGroup(FeatureOwners.CORE, group);
	}

	/// <summary>Opens the scope of the configuration rules from the drivers scope and runs a callback against it, so that the verb of a driver package puts in force, or takes out, the rules that belong to its platform in the same call.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="configure">A callback that receives the scope builder; the verbs that supply the volatile-line rules of a config family are extension methods on it.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns. The scope is the one of the default domain, whichever builder the drivers scope came from: the drivers and the configuration rules belong to the whole container, so a verb of a package that is called
	/// once for each credential domain does not write the information that a rule verb of a keyed builder would, on top of the one that the driver verbs write already. Opening the scope records nothing; the verbs that the callback calls record themselves.
	/// An exception from the callback reaches the caller unchanged, and what the callback did before it threw stays done.
	/// </para>
	/// </remarks>
	public static IDriversBuilder ConfigureConfigRules(this IDriversBuilder drivers, Action<IConfigRulesBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new ConfigRulesBuilder(drivers.Services, name: null));
		return drivers;
	}

	/// <summary>Removes a driver, and everything that is attached to it.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="deviceType">The key of the driver: the name of its platform, for example <c>linux</c>.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is blank or not a valid name.</exception>
	/// <remarks>The generic driver is protected: removing it is a problem. See <see cref="IDriversBuilder.Remove"/>.</remarks>
	public static IDriversBuilder RemoveDriver(this IDriversBuilder drivers, string deviceType)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(FeatureOwners.CORE, deviceType);
	}

	/// <summary>Sets the key that a driver's sessions send for Enter, in place of the one its platform description gives.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="deviceType">The key of the driver: the name of its platform, for example <c>mikrotik_routeros</c>.</param>
	/// <param name="sequence">The characters, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c>, compared ignoring case (<see cref="EnterSequenceText"/>).</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is blank or not a valid name, or <paramref name="sequence"/> is empty, longer than two characters or not a carriage return or a line feed; nothing is changed.</exception>
	/// <remarks>
	/// <para>
	/// This is the second layer of the Enter sequence, above the description of the platform and below the settings of a credential domain, a device and a connection (<see cref="NetTillerOptions.EnterSequence"/>, <see cref="DeviceTarget.EnterSequence"/>,
	/// <see cref="DeviceConnectionOptions.EnterSequence"/>). It works for every driver, whether or not the package of the driver has options of its own, and it composes with them: it is kept apart from the driver itself, so an update of the
	/// driver does not lose it. A call replaces an earlier call. The driver must be in the drivers scope when the verb is called, since a verb that did nothing without saying so would be a start-up problem: add it first. Removing the driver removes the setting.
	/// </para>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .ConfigureDrivers(static drivers => drivers
	///         .AddMikroTikDriver()
	///         .UpdateEnterSequence("mikrotik_routeros", "CR"));
	/// </code>
	/// </remarks>
	public static IDriversBuilder UpdateEnterSequence(this IDriversBuilder drivers, string deviceType, string sequence)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.UpdateEnterSequence(drivers, FeatureOwners.CORE, deviceType, sequence);
		return drivers;
	}

	/// <summary>Adds an alias that resolves like an existing device type.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="alias">The new device type.</param>
	/// <param name="existingDeviceType">A device type that is registered: the key of a driver, or a name that a driver is registered under.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="alias"/> or <paramref name="existingDeviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An argument is blank, or <paramref name="alias"/> is not a valid name.</exception>
	/// <exception cref="DeviceUnsupportedException"><paramref name="existingDeviceType"/> is not registered.</exception>
	/// <remarks>
	/// The alias resolves to the driver of its target. An alias whose name is taken is a problem.
	/// The alias goes when its target is removed, whoever added the alias.
	/// </remarks>
	public static IDriversBuilder AddAlias(this IDriversBuilder drivers, string alias, string existingDeviceType)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.AddAlias(drivers, FeatureOwners.CORE, alias, existingDeviceType);
		return drivers;
	}

	/// <summary>Removes an alias that was added with <see cref="AddAlias"/>.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="alias">The alias, compared ignoring case.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="alias"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="alias"/> is blank or not a valid name.</exception>
	/// <remarks>An alias that is not there removes nothing and is information. The aliases that a description lists are part of the driver and are not removed by this verb.</remarks>
	public static IDriversBuilder RemoveAlias(this IDriversBuilder drivers, string alias)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.RemoveAlias(drivers, FeatureOwners.CORE, alias);
		return drivers;
	}

	/// <summary>Adds the command set of a file transfer under its name.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="commandSet">The command set; a platform descriptor selects it with <see cref="PlatformDescriptor.FileTransferPlatform"/> equal to its <see cref="FileTransferCommandSet.Name"/>.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="commandSet"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="commandSet"/> is blank or not a valid name.</exception>
	/// <remarks>
	/// <para>
	/// A command set whose name is held already, with another instance, is a problem and changes nothing: remove the held one first, with <see cref="RemoveFileTransferCommandSet"/>, to replace it.
	/// The library holds no command set of its own: a vendor package adds the set of its platforms together with its driver. Names are compared ordinally. The instance is kept and shared by every transfer, so it holds no state of a transfer. A command set is independent of the drivers
	/// when it is added: the registry does not check that a driver names it, or that a name a descriptor gives is registered. It goes with the last driver whose descriptor names it, when that driver is removed.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddFileTransferCommandSet(this IDriversBuilder drivers, FileTransferCommandSet commandSet)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.AddCommandSet(drivers, FeatureOwners.CORE, commandSet);
		return drivers;
	}

	/// <summary>Removes the command set of a file transfer.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="name">The name of the command set, compared ordinally.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not a valid name.</exception>
	/// <remarks>A transfer to a device whose descriptor names the command set is refused until it is added again. A set that is not there removes nothing and is information.</remarks>
	public static IDriversBuilder RemoveFileTransferCommandSet(this IDriversBuilder drivers, string name)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.RemoveCommandSet(drivers, FeatureOwners.CORE, name);
		return drivers;
	}

	/// <summary>Adds an extension to a platform.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extension">The extension; it is held under its <see cref="IPlatformExtension.Key"/>.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="extension"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="platform"/> is blank or not a platform name, the key of <paramref name="extension"/> does not follow the grammar of a key, or <paramref name="extension"/> does not validate. The message names the
	/// rule that is broken and never quotes the platform; the key is quoted only inside the <c>Extensions[key]</c> path of the message about an extension that does not validate, after the key has passed the grammar of a key.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The extension is shown by <see cref="DeviceDriverRegistry.TryGetPlatform"/> in <see cref="PlatformDescriptor.Extensions"/> of every key of the platform. It works for a built-in platform, an alias, and a platform that another package adds
	/// before or after the call, so the order of the calls does not matter. The description of the driver is not changed.
	/// </para>
	/// <para>
	/// Equal values added again are one. A key that holds another value, or that the description of the platform holds, is a problem and changes nothing: <see cref="UpdatePlatformExtension"/> replaces the value. The extension
	/// goes when its platform is removed, whoever attached it, and a driver that is added again later has no extension. Whether a driver is registered for the platform is not checked here; the validation of the options
	/// reports an extension that no driver takes (<see cref="DeviceDriverRegistry.VerifyExtensions"/>).
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddPlatformExtension(this IDriversBuilder drivers, string platform, IPlatformExtension extension)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.AddExtension(drivers, FeatureOwners.CORE, platform, extension);
		return drivers;
	}

	/// <summary>Replaces an extension of a platform, whether the extension was attached or the description of the platform holds it.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extension">The extension that replaces the value held under its <see cref="IPlatformExtension.Key"/>.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="extension"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The arguments are refused for the reasons given for <see cref="AddPlatformExtension"/>.</exception>
	/// <remarks>A key that holds no value, neither attached nor in the description of a driver that is registered, is a problem and nothing is attached. This is how a host applies a site policy to a platform it does not own.</remarks>
	public static IDriversBuilder UpdatePlatformExtension(this IDriversBuilder drivers, string platform, IPlatformExtension extension)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.UpdateExtension(drivers, FeatureOwners.CORE, platform, extension);
		return drivers;
	}

	/// <summary>Removes an extension of a platform, whether the extension was attached or the description of the platform holds it.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="extensionKey">The key of the extension.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="extensionKey"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is blank or not a platform name, or <paramref name="extensionKey"/> does not follow the grammar of a key.</exception>
	/// <remarks>A key that holds no value removes nothing and is information.</remarks>
	public static IDriversBuilder RemovePlatformExtension(this IDriversBuilder drivers, string platform, string extensionKey)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.RemoveExtension(drivers, FeatureOwners.CORE, platform, extensionKey);
		return drivers;
	}

	/// <summary>Adds a signature that recognizes a platform to the signatures its description holds.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="signature">The signature.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="signature"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is blank or not a platform name, or <paramref name="signature"/> does not validate; the message lists every problem by path and quotes no value.</exception>
	/// <remarks>
	/// The detector of device types reads the signature from the platform of the registry (<see cref="PlatformDescriptor.Detection"/>). A signature for a platform that no driver is registered for is a problem and is not added,
	/// because a detection plan lists only platforms that are registered. The signature goes when its platform is removed, whoever added it. Adding the same signature again changes nothing.
	/// </remarks>
	public static IDriversBuilder AddDetectionSignature(this IDriversBuilder drivers, string platform, DetectionSignature signature)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.AddSignature(drivers, FeatureOwners.CORE, platform, signature);
		return drivers;
	}

	/// <summary>Removes a signature that was added with <see cref="AddDetectionSignature"/>.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="signature">The signature, compared by value.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="signature"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is blank or not a platform name.</exception>
	/// <remarks>A signature that is not there removes nothing and is information. The signatures that the description of a platform holds are part of the driver; change them with <see cref="IDriversBuilder.Update"/>.</remarks>
	public static IDriversBuilder RemoveDetectionSignature(this IDriversBuilder drivers, string platform, DetectionSignature signature)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		DriverOperations.RemoveSignature(drivers, FeatureOwners.CORE, platform, signature);
		return drivers;
	}
}
