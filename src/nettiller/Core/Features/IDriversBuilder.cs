// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The scope of the verbs that supply the device drivers and the data attached to them.
/// </summary>
/// <remarks>
/// <para>
/// A package that supplies drivers adds them with extension methods on this interface, so a vendor package adds its drivers without a reference to the package that owns the driver registry. The four members are the
/// primitives such a verb is written with: they take the owner first, a constant, the full name of the assembly of the package that defines the verb, and they record what they did in the feature log
/// (<see cref="FeatureCatalog"/>) at the call, because the callback of <c>ConfigureDrivers</c> runs at once. The drivers belong to the whole container: a call from the builder of a credential domain is information that it applies to
/// every domain.
/// </para>
/// <para>
/// The data that is attached to a driver (aliases, file-transfer command sets, platform extensions, detection signatures) has verbs of its own (<see cref="DriversBuilderExtensions"/>). A driver is identified by the
/// <see cref="PlatformDescriptor.Name"/> of its description, compared ignoring case. Adding a driver whose key is held by another owner is a problem and changes nothing; removing a driver that is not there is information;
/// updating one that is not there is a problem. Removing a driver removes everything that is attached to it, whoever attached it, and each dependent that another owner attached is reported as information that names that
/// owner. The generic driver, which serves the terminal servers too, is protected: removing it is a problem. The builder is for configuration time and is not thread-safe.
/// </para>
/// </remarks>
public interface IDriversBuilder : IFeatureBuilder
{
	/// <summary>Adds a driver.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="driver">The driver to add.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="driver"/>, or a member of <paramref name="driver"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or the group of <paramref name="driver"/> is not a valid name, or the description of its platform does not validate; the message lists every problem by path and quotes no value.</exception>
	/// <remarks>
	/// <para>
	/// Adding a driver again from the same owner changes nothing, also when the verb builds the definition anew on each call (a verb of a package is called once for each credential domain); the call is information when the
	/// definition is not the same object, never a problem. A key that another owner holds is a problem and the driver is
	/// not added; a driver whose name or alias is taken by another driver or by an alias is a problem too. A driver is
	/// added under its name and under every alias, one key each: a key names a platform and never a protocol, because the
	/// session protocol of a call comes from its credential domain.
	/// </para>
	/// </remarks>
	IDriversBuilder Add(string owner, DriverDefinition driver);

	/// <summary>Removes a driver and everything that is attached to it.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly. It is the actor that is recorded and never a filter: any owner may remove a driver.</param>
	/// <param name="deviceType">The key of the driver, which is the <see cref="PlatformDescriptor.Name"/> of its platform.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="deviceType"/> is blank.</exception>
	/// <remarks>
	/// <para>
	/// The driver goes with every key it was registered under (its name and its aliases), and with what is attached to it: the aliases that point at it, the platform extensions and the
	/// detection signatures that were attached to its platform, the file-transfer command set that no other driver uses, and the names of its platform in the template fallbacks of the other drivers. A key that is not the key of a
	/// driver, including an alias of one, removes nothing and is information. The generic driver is protected: removing it is a problem and changes nothing.
	/// </para>
	/// </remarks>
	IDriversBuilder Remove(string owner, string deviceType);

	/// <summary>Removes every driver of a group.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly. It is the actor that is recorded and never a filter.</param>
	/// <param name="group">The group, compared ignoring case.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="group"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="group"/> is not a valid name.</exception>
	/// <remarks>The protected generic driver is not removed, whatever group it is in. A group that has no driver removes nothing and is information. Each driver goes as described for <see cref="Remove"/>.</remarks>
	IDriversBuilder RemoveGroup(string owner, string group);

	/// <summary>Changes a driver that is there, in place.</summary>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly. It is the actor that is recorded and never a filter; the driver keeps the owner that added it.</param>
	/// <param name="deviceType">The key of the driver, which is the <see cref="PlatformDescriptor.Name"/> of its platform.</param>
	/// <param name="change">Receives the definition of the driver and returns the definition that replaces it.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/>, <paramref name="deviceType"/> or <paramref name="change"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="deviceType"/> is blank, or the definition that <paramref name="change"/> returns has a group that is not a valid name or a platform that does not validate.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="change"/> returned <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A driver that is not there is a problem, because a verb that the host called must not do nothing without saying so. A change that gives the platform another name is a problem as well, because the name is the key,
	/// and so is one that takes a name or alias of another driver; the driver is left as it was. The data attached to the driver stays attached. This is how a host changes the factory of a driver without removing the driver
	/// and what hangs on it; the Linux package wraps it as <c>UpdateLinuxDriver</c>, which gives the Linux driver the command that reads its configuration.
	/// </para>
	/// </remarks>
	IDriversBuilder Update(string owner, string deviceType, Func<DriverDefinition, DriverDefinition> change);
}
