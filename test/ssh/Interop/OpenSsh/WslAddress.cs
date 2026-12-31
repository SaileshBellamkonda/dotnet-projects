// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Interop.OpenSsh;

/// <summary>
/// The address of the machine of WSL, at which these tests reach published ports when WSL uses its default (NAT)
/// networking. The relay that serves those ports on the loopback of Windows stalls large transfers on some machines,
/// hosted runners of CI among them; the address of the machine goes around it.
/// </summary>
internal static class WslAddress
{
	/// <summary>Makes Berth name published ports by that address, unless a host name is set already or WSL is not in use.</summary>
	/// <param name="cancellationToken">A token that cancels the search.</param>
	/// <returns>A task that completes when the name is set or left as it is.</returns>
	public static async Task UseForPublishedPortsAsync(CancellationToken cancellationToken)
	{
		if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GB_BERTH_RUNTIME") is not "wsl" || !string.IsNullOrEmpty(BerthSettings.DockerHostOverride))
		{
			return;
		}

		// The distribution that Berth made; every distribution of WSL shares one machine and so one address.
		string[] distributions = (await RunAsync(cancellationToken, "--list", "--quiet")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string distribution = distributions.First(static name => name.StartsWith("berth-", StringComparison.Ordinal));

		// With mirrored networking the machine has the addresses of Windows, and the loopback is the way to it.
		if ((await ExecuteAsync(distribution, "wslinfo --networking-mode", cancellationToken)).Trim() != "nat")
		{
			return;
		}

		// 1.1.1.1 via 172.20.0.1 dev eth0  src 172.20.1.2
		string route = await ExecuteAsync(distribution, "ip -4 route get 1.1.1.1", cancellationToken);
		string[] words = route.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		int source = Array.IndexOf(words, "src");
		if (source < 0 || source + 1 >= words.Length)
		{
			throw new InvalidOperationException($"The distribution {distribution} of WSL has no address: {route}");
		}

		BerthSettings.DockerHostOverride = words[source + 1];
	}

	private static Task<string> ExecuteAsync(string distribution, string script, CancellationToken cancellationToken) =>
		RunAsync(cancellationToken, "--distribution", distribution, "--user", "root", "--exec", "/bin/sh", "-c", script);

	private static async Task<string> RunAsync(CancellationToken cancellationToken, params string[] arguments)
	{
		ProcessStartInfo start = new("wsl.exe", arguments) { RedirectStandardOutput = true };
		start.Environment["WSL_UTF8"] = "1";
		using Process process = Process.Start(start)!;
		string output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
		await process.WaitForExitAsync(cancellationToken);

		return output;
	}
}
