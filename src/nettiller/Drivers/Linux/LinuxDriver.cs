// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Linux shell driver: the shell is the CLI, and "enable" and "configuration" mode mean root.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see <see cref="LinuxPlatform"/>): the prompts <c>$</c> and <c>#</c>, <c>sudo -s</c> as the privileged mode and as the configuration mode, and no save,
/// commit, or error patterns. The class adds what is specific to a host and not to the platform: the command that reads its configuration, and the text of the error when <c>sudo</c> fails.
/// </para>
/// </remarks>
internal sealed class LinuxDriver : DeviceDriver
{
	private const string FAILED_ELEVATION_MESSAGE =
		"The session could not elevate privileges to root through the privileged-mode command of this driver, because the credentials supplied were not accepted. No further attempt was made.";

	private string? _runningConfigCommand;

	/// <summary>Initializes a new instance of the <see cref="LinuxDriver"/> class.</summary>
	public LinuxDriver()
		: base(LinuxPlatform.Descriptor)
	{
	}

	/// <summary>Gets the command that reads the configuration of the host, for example <c>cat /etc/ssh/sshd_config</c>.</summary>
	/// <value>A single-line command without control characters, or <see langword="null"/> (the default) when the host has no configuration to read.</value>
	/// <exception cref="ArgumentException">Thrown at assignment when the value is blank, spans several lines, or contains a control character; the message never quotes the value.</exception>
	/// <remarks>
	/// <para>
	/// A Linux host has no built-in configuration, so there is nothing to retrieve until a host names a command. The command runs in the
	/// current shell; keep it to files whose content may be stored and shown in snapshots and workflow history.
	/// </para>
	/// <para>
	/// The registry creates a new driver for every session, so the factory of the definition creates a new instance and the command is a value the factory captures. A host does not construct the driver: it names the command with
	/// <see cref="LinuxDriverExtensions.UpdateLinuxDriver"/>, which keeps the command set of the file transfer and everything else attached to the driver.
	/// </para>
	/// </remarks>
	internal string? RunningConfigCommand
	{
		get => _runningConfigCommand;
		init => _runningConfigCommand = ValidateConfigCommand(value);
	}

	/// <inheritdoc/>
	protected override string EnableFailureMessage => FAILED_ELEVATION_MESSAGE;

	/// <inheritdoc/>
	/// <returns>The <see cref="RunningConfigCommand"/> for <see cref="ConfigSource.Running"/>; <see langword="null"/> for every other source, and when the host has no such command.</returns>
	public override string? GetConfigCommand(ConfigSource source) => source == ConfigSource.Running ? _runningConfigCommand : null;

	/// <summary>Checks the command that reads the configuration of a host and returns it trimmed.</summary>
	/// <param name="value">The command, or <see langword="null"/> for a host that has none.</param>
	/// <returns>The trimmed command, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="value"/> is blank, spans several lines, or contains a control character; the message never quotes the value.</exception>
	internal static string? ValidateConfigCommand(string? value)
	{
		if (value is null)
		{
			return null;
		}

		// The command is never quoted: a command can carry a secret.
		if (string.IsNullOrWhiteSpace(value))
		{
			throw new ArgumentException("The running configuration command must not be blank; use null when there is none.", nameof(value));
		}

		if (value.Any(char.IsControl))
		{
			throw new ArgumentException("The running configuration command must be a single line without control characters (line breaks, tabs, escape sequences).", nameof(value));
		}

		return value.Trim();
	}
}
