// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The commands with which a platform displays its configuration.
/// </summary>
/// <remarks>
/// <para>
/// A platform names one command for each stored configuration it can display. A source without a command is not available on the platform: asking for it fails before a session is opened
/// (<see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/>), and so does a request on a platform that names none (<c>linux</c>, <c>generic</c>), unless the caller names the command
/// itself (<see cref="Configuration.ConfigRetrievalOptions.Command"/>). How long the device may take to print the configuration is not part of this description: it is
/// <see cref="TimingSpec.ConfigRetrievalTimeout"/>.
/// </para>
/// <para>
/// The commands run as ordinary commands of the session, after the setup of the platform has turned paging off, so they are read-only. The text a command prints is judged by
/// <see cref="ErrorScope.Retrieval"/> patterns of the platform and by the rejection texts every platform shares before it counts as a configuration.
/// </para>
/// </remarks>
public sealed record ConfigRetrievalSpec
{
	/// <summary>Gets the command that displays the running (active) configuration.</summary>
	/// <value>One line of printable text, for example <c>show running-config</c>, or <see langword="null"/> (the default) when the platform cannot display it.</value>
	public string? RunningCommand { get; init; }

	/// <summary>Gets the command that displays the startup (stored) configuration.</summary>
	/// <value>One line of printable text, for example <c>show startup-config</c>, or <see langword="null"/> (the default) when the platform has no stored configuration to display.</value>
	public string? StartupCommand { get; init; }

	/// <summary>Gets the expression that matches a line of the reply that is no part of the configuration.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) to keep every line. It is matched against one line at a time, without its line feed and the carriage
	/// returns at its end, and a line that it matches is left out of the text that is returned and hashed. It is for what a device prints into a session on its own, such as a log message; an expression that can
	/// match a line of a configuration loses that line.
	/// </value>
	public string? OmittedLinePattern { get; init; }

	/// <summary>Gets the command that displays a configuration.</summary>
	/// <param name="source">Which configuration to display.</param>
	/// <returns>The command, or <see langword="null"/> when the platform cannot display that configuration.</returns>
	public string? CommandFor(ConfigSource source) => source switch
	{
		ConfigSource.Running => RunningCommand,
		ConfigSource.Startup => StartupCommand,
		_ => null,
	};

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Command(violations, $"{path}.{nameof(RunningCommand)}", RunningCommand, required: false);
		DescriptorChecks.Command(violations, $"{path}.{nameof(StartupCommand)}", StartupCommand, required: false);

		if (OmittedLinePattern is not null)
		{
			DescriptorChecks.Pattern(violations, $"{path}.{nameof(OmittedLinePattern)}", OmittedLinePattern, RegexOptions.None);
		}

		if (RunningCommand is { } running && string.IsNullOrWhiteSpace(running))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(RunningCommand)}", "A command that is present must not be blank; use null for none.");
		}

		if (StartupCommand is { } startup && string.IsNullOrWhiteSpace(startup))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(StartupCommand)}", "A command that is present must not be blank; use null for none.");
		}
	}
}
