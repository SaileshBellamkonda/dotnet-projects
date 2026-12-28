// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The command line that makes this program a network process.</summary>
/// <remarks>
/// <para>
/// The arguments are the marker, the identifier of the parent process, the mode, the identity to take and the name of
/// the server, which is empty for the unnamed one. They hold no secret: any user can read a command line.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="Parent">The process that started this one.</param>
/// <param name="Mode">What the process is for.</param>
/// <param name="ServerName">The name of the server, or <see langword="null"/>.</param>
/// <param name="Account">The account to take, or <see langword="null"/> to keep the identity of the parent.</param>
/// <param name="Restricted">Whether a Windows network process has to run under the restricted token.</param>
internal sealed record SshNetworkArguments(int Parent, string Mode, string? ServerName, SshLinuxAccount? Account = null, bool Restricted = false)
{
	/// <summary>Stands for no change of identity.</summary>
	public const string KEEP = "keep";

	/// <summary>Says that a Windows network process has to run under the restricted token.</summary>
	public const string RESTRICTED = "restricted";

	public const string MARKER = "--goldbull-ssh-network";

	/// <summary>Only the hello, with no client.</summary>
	public const string CHECK = "check";

	/// <summary>The mode of a process that serves one connection, whose socket it was given.</summary>
	public const string SERVE = "serve";

	/// <summary><see cref="CHECK"/> for a server with operating system accounts.</summary>
	public const string CHECK_ACCOUNTS = "check-accounts";

	/// <summary><see cref="SERVE"/> for a server with operating system accounts.</summary>
	public const string SERVE_ACCOUNTS = "serve-accounts";

	/// <summary>Begins the mode of a process that runs a helper role, whose name follows.</summary>
	public const string HELPER = "helper:";

	public static IReadOnlyList<string> Compose(
		SshNetworkCommand command,
		string mode,
		string? serverName,
		SshLinuxAccount? account,
		bool restricted = false) =>
	[
		.. command.Prefix,
		MARKER,
		Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
		mode,
		account?.ToString() ?? (restricted ? RESTRICTED : KEEP),
		serverName ?? "",
		.. command.Suffix,
	];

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

		if (args is [_, var parent, var mode, var identity, var name, ..]
			&& int.TryParse(parent, NumberStyles.None, CultureInfo.InvariantCulture, out int process)
			&& (mode is CHECK or SERVE or CHECK_ACCOUNTS or SERVE_ACCOUNTS || (mode.StartsWith(HELPER, StringComparison.Ordinal) && mode.Length > HELPER.Length)))
		{
			bool restricted = identity == RESTRICTED;
			SshLinuxAccount? account = identity == KEEP || restricted ? null : SshLinuxAccount.Parse(identity);

			// Anything else than the word or an unprivileged account never means that the identity stays.
			if (account is not null || identity == KEEP || restricted)
			{
				return new SshNetworkArguments(process, mode, name.Length == 0 ? null : name, account, restricted);
			}
		}

		throw new ArgumentException("The arguments of a network process are not complete.", nameof(args));
	}
}
