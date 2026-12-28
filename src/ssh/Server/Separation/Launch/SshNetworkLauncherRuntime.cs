// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Finds the .NET runtime a network process is to use.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshNetworkLauncherRuntime
{
	/// <summary>Gets where a network process that does not carry its runtime is told to find it.</summary>
	/// <returns>The folder above <c>shared/&lt;framework&gt;/&lt;version&gt;</c>, or <see langword="null"/> when nothing is said.</returns>
	public static string? Root()
	{
		if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } configured)
		{
			return configured;
		}

		DirectoryInfo? root = new DirectoryInfo(Path.TrimEndingDirectorySeparator(RuntimeEnvironment.GetRuntimeDirectory())).Parent?.Parent?.Parent;
		string host = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

		return root is not null && File.Exists(Path.Combine(root.FullName, host)) ? root.FullName : null;
	}
}
