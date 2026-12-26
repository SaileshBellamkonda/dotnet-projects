// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>The environment of the programs of an account, built from nothing.</summary>
/// <remarks>
/// <para>
/// In this order: a fixed <c>PATH</c>, the variables of the login of the system, those of the session, and last
/// <c>HOME</c>, <c>USER</c>, <c>LOGNAME</c> and <c>SHELL</c> of the account. A variable of the session replaces neither of
/// these nor <c>PATH</c>, and one that changes what a program loads or runs before its own code, such as
/// <c>LD_PRELOAD</c> (ld.so(8)), is left out, so that the shell of an account without a login cannot be replaced.
/// </para>
/// <para>Specification: RFC 4254 section 6.4.</para>
/// </remarks>
internal static class SshUserEnvironment
{
	private const string PATH = "/usr/local/bin:/usr/bin:/bin";
	private const string ROOT_PATH = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
	private const string SYSTEM_SHELL = "/bin/sh";

	/// <summary>The names a session cannot set.</summary>
	public static readonly IReadOnlySet<string> Identity = new HashSet<string>(["HOME", "USER", "LOGNAME", "SHELL", "PATH"], StringComparer.Ordinal);

	/// <summary>Gets the shell of an account, the system's one where it names none (passwd(5)).</summary>
	public static string Shell(SshAccount account) => account.Shell.Length == 0 ? SYSTEM_SHELL : account.Shell;

	/// <summary>Builds the environment of a program.</summary>
	/// <param name="account">The account.</param>
	/// <param name="login">The variables the login of the system set.</param>
	/// <param name="session">The variables of the session.</param>
	/// <returns>Each name and value.</returns>
	public static Dictionary<string, string> Compose(
		SshAccount account,
		IReadOnlyDictionary<string, string> login,
		IReadOnlyDictionary<string, string> session)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal) { ["PATH"] = account.Id == "0" ? ROOT_PATH : PATH };

		foreach ((string name, string value) in login)
		{
			variables[name] = value;
		}

		foreach ((string name, string value) in session)
		{
			if (!Identity.Contains(name) && !Loads(name))
			{
				variables[name] = value;
			}
		}

		variables["HOME"] = account.HomeDirectory;
		variables["USER"] = account.Name;
		variables["LOGNAME"] = account.Name;
		variables["SHELL"] = Shell(account);

		// A name with '=' would set another variable, and a zero would cut the text short.
		foreach ((string name, string value) in variables.ToArray())
		{
			if (name.Length == 0 || name.AsSpan().ContainsAny('=', '\0') || value.Contains('\0', StringComparison.Ordinal))
			{
				_ = variables.Remove(name);
			}
		}

		return variables;
	}

	// What the dynamic loader (ld.so(8)), the C library or a shell (bash(1), and the files zsh and fish read for any
	// command) acts on before the program's own code runs.
	private static bool Loads(string name) =>
		name.StartsWith("LD_", StringComparison.Ordinal) || name.StartsWith("BASH_", StringComparison.Ordinal)
		|| name.StartsWith("MALLOC_", StringComparison.Ordinal) || name.StartsWith("XDG_CONFIG_", StringComparison.Ordinal)
		|| name.StartsWith("XDG_DATA_", StringComparison.Ordinal)
		|| name is "BASHOPTS" or "BASHPID" or "CDPATH" or "ENV" or "FPATH" or "GCONV_PATH" or "GLIBC_TUNABLES"
			or "GLOBIGNORE" or "HOSTALIASES" or "IFS" or "LOCALDOMAIN" or "LOCPATH" or "NLSPATH" or "POSIXLY_CORRECT"
			or "PROMPT_COMMAND" or "PS0" or "PS1" or "PS2" or "PS4" or "RES_OPTIONS" or "SHELLOPTS" or "ZDOTDIR";
}
