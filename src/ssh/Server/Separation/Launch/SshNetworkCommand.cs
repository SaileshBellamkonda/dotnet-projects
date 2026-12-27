// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The program that is started as a network process.</summary>
/// <remarks>
/// <para>
/// Its arguments are <paramref name="Prefix"/>, then what the launcher of the role adds, then <see cref="Suffix"/>.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="Path">The full path of the executable.</param>
/// <param name="Prefix">What comes before the arguments of the role: the assembly, when the executable is <c>dotnet</c>.</param>
internal sealed record SshNetworkCommand(string Path, IReadOnlyList<string> Prefix)
{
	/// <summary>Gets what comes after the arguments of the role.</summary>
	/// <value>Empty unless a test sets it.</value>
	public IReadOnlyList<string> Suffix { get; init; } = [];

	/// <summary>Gets the command that starts this same program again.</summary>
	/// <returns>The executable of this process, with its assembly when it runs as <c>dotnet app.dll</c>.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the system does not say what is running.</exception>
	public static SshNetworkCommand Current()
	{
		string path = Environment.ProcessPath
			?? throw new InvalidOperationException("The path of this executable is not known.");

		// The host is dotnet.exe on Windows.
		if (System.IO.Path.GetFileNameWithoutExtension(path) != "dotnet")
		{
			return new SshNetworkCommand(path, []);
		}

		// The first of the command line arguments is then the assembly that dotnet was given.
		return Assembly.GetEntryAssembly() is not null && Environment.GetCommandLineArgs() is [{ Length: > 0 } assembly, ..]
			? new SshNetworkCommand(path, [System.IO.Path.GetFullPath(assembly)])
			: throw new InvalidOperationException("The assembly of this program is not known.");
	}
}
