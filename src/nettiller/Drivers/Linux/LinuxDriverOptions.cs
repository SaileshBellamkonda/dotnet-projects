// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// The settings of the Linux driver that a host can change with <see cref="LinuxDriverExtensions.UpdateLinuxDriver"/>.
/// </summary>
/// <remarks>
/// A Linux host has no configuration of its own to read, so the one setting is the command that reads it. The options of every call start from their defaults: a second call to the update verb replaces what the first one set.
/// </remarks>
public sealed class LinuxDriverOptions
{
	private string? _runningConfigCommand;

	/// <summary>Gets or sets the command that reads the configuration of the host, for example <c>cat /etc/ssh/sshd_config</c>.</summary>
	/// <value>A single-line command without control characters, or <see langword="null"/> (the default) when the host has no configuration to read.</value>
	/// <exception cref="ArgumentException">Thrown at assignment when the value is blank, spans several lines, or contains a control character; the message never quotes the value.</exception>
	/// <remarks>
	/// A Linux host has no built-in configuration, so there is nothing to retrieve until a host names a command. The command runs in the current shell; keep it to files whose content may be stored and shown in snapshots and workflow
	/// history. The value is trimmed of white space at the ends.
	/// </remarks>
	public string? RunningConfigCommand
	{
		get => _runningConfigCommand;
		set => _runningConfigCommand = LinuxDriver.ValidateConfigCommand(value);
	}

	/// <summary>Gets or sets the key that the sessions of the driver send for Enter.</summary>
	/// <value><c>CR</c>, <c>LF</c> or <c>CRLF</c> (any case), or one or two carriage return or line feed characters, which are stored as the characters; <see langword="null"/> (the default) leaves the setting as it is.</value>
	/// <exception cref="ArgumentException">Thrown at assignment when the value is empty or is not one of those; the message never quotes the value.</exception>
	/// <remarks>
	/// It is the setting that <see cref="DriversBuilderExtensions.UpdateEnterSequence"/> makes for the driver, and the later of the two calls wins. A call that leaves it <see langword="null"/> does not clear what an earlier call set. The settings
	/// of a credential domain, a device and a connection win over it.
	/// </remarks>
	public string? EnterSequence
	{
		get;
		set => field = value is null ? null : EnterSequenceText.Parse(value, nameof(EnterSequence));
	}
}
