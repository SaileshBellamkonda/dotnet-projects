// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The command line that makes this program a network process.</summary>
/// <remarks>
/// <para>
/// The arguments are the marker, the identifier of the parent process, the mode and the name of the server, which is
/// empty for the unnamed one. They hold no secret: any user can read a command line.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="Parent">The process that started this one.</param>
/// <param name="Mode">What the process is for.</param>
/// <param name="ServerName">The name of the server, or <see langword="null"/>.</param>
internal sealed record SshNetworkArguments(int Parent, string Mode, string? ServerName)
{
	public const string MARKER = "--goldbull-ssh-network";

	/// <summary>Only the hello, with no client.</summary>
	public const string CHECK = "check";

	/// <summary>The mode of a process that serves one connection, whose socket it was given.</summary>
	public const string SERVE = "serve";

	public static IReadOnlyList<string> Compose(SshNetworkCommand command, string mode, string? serverName) =>
		[.. command.Prefix, MARKER, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), mode, serverName ?? "", .. command.Suffix];

	/// <summary>Reads the arguments of a program.</summary>
	/// <param name="args">What <c>Main</c> was given.</param>
	/// <returns>The arguments of a network process, or <see langword="null"/> when this is not one.</returns>
	/// <exception cref="ArgumentException">Thrown when the marker is there and what follows it is not as written.</exception>
	public static SshNetworkArguments? Parse(IReadOnlyList<string> args)
	{
		if (args is not [MARKER, ..])
		{
			return null;
		}

		return args is [_, var parent, var mode, var name, ..]
			&& int.TryParse(parent, NumberStyles.None, CultureInfo.InvariantCulture, out int process)
			&& mode is CHECK or SERVE
				? new SshNetworkArguments(process, mode, name.Length == 0 ? null : name)
				: throw new ArgumentException("The arguments of a network process are not complete.", nameof(args));
	}
}
