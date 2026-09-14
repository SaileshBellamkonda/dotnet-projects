// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// The verbs of the Linux package on the drivers scope of the NetTiller builder: the verbs that add and remove the Linux driver, and the verb that changes its settings.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>linux</c> and no alias, over SSH; it is not part of
/// <c>AddNetTiller()</c>, so a host that talks to a Linux host adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprint and the port-state profile are part of its
/// description, and the command set of the file transfer to a Linux host (the commands that check, stage, move, hash and delete a file through the shell) is registered with it. The platform applies no configuration pattern of its own and so brings no configuration rule.
/// </para>
/// <para>
/// The driver has one setting a host can change, the command that reads the configuration of the host, which <see cref="UpdateLinuxDriver"/> names.
/// </para>
/// </remarks>
public static class LinuxDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Linux";

	/// <summary>The group of the driver, which the group verb of the drivers scope removes it by.</summary>
	internal const string GROUP = "Linux";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing. The factory makes a new driver for every session.
	private static readonly DriverDefinition _definition = new(GROUP, LinuxPlatform.Descriptor, static _ => new LinuxDriver());

	// One instance serves every transfer and every call: adding the command set again is recognized as the same item.
	private static readonly LinuxFileTransferCommandSet _commandSet = new();

	/// <summary>Adds the Linux driver and the command set of the file transfer it names to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>linux</c> and the owner of this package, in the group <c>Linux</c>, and so is the command set that its description names (<see cref="PlatformDescriptor.FileTransferPlatform"/>). Adding it again changes nothing. A driver of another owner under the same key is a problem:
	/// the driver is not added, the command set still is, and the problem fails start-up validation. A host that adds the driver again after <see cref="UpdateLinuxDriver"/> gets the update kept, because the definition that is held is the one that the update made.
	/// </remarks>
	public static IDriversBuilder AddLinuxDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);
		return drivers.AddFileTransferCommandSet(_commandSet);
	}

	/// <summary>Removes the Linux driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it: its detection fingerprint and its port-state profile are part of its description, and the command set of the file transfer goes with the last driver whose description names it. A host that does not hold the driver
	/// gets information and nothing changes. The verbs of the drivers scope that remove a driver by key or by group take out the same things, because the platform has no configuration rule that stays behind.
	/// </remarks>
	public static IDriversBuilder RemoveLinuxDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(OWNER, LinuxPlatform.Descriptor.Name);
	}

	/// <summary>Changes the settings of the Linux driver, for example the command that reads the configuration of the host.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="configure">Receives the options, which start from their defaults, and sets them.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs at once, and the driver is changed in place: the command set, the port-state profile and everything else that hangs on the driver stay, and the driver that the registry creates for each session carries the options. A call replaces what an earlier call set, because the
	/// options start from their defaults each time. A driver that is not in the drivers scope when the verb is called is a start-up problem, because the verb must not do nothing without saying so: add the driver first, with <see cref="AddLinuxDriver"/> or the umbrella package. A value that the options refuse
	/// (a blank command, or one with a line break or another control character) throws from the assignment, before anything is changed.
	/// </para>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .ConfigureDrivers(static drivers => drivers
	///         .AddLinuxDriver()
	///         .UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/ssh/sshd_config"));
	/// </code>
	/// </remarks>
	public static IDriversBuilder UpdateLinuxDriver(this IDriversBuilder drivers, Action<LinuxDriverOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(configure);

		LinuxDriverOptions options = new();
		configure(options);
		string? command = options.RunningConfigCommand;

		IDriversBuilder updated = drivers.Update(OWNER, LinuxPlatform.Descriptor.Name, definition => definition with { Factory = _ => new LinuxDriver { RunningConfigCommand = command } });
		return options.EnterSequence is { } enterSequence ? updated.UpdateEnterSequence(LinuxPlatform.Descriptor.Name, enterSequence) : updated;
	}
}
