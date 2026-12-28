#nullable enable

using System;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Makes sure the Windows firewall lets the containers of a NAT network reach the relays of the host.
/// </summary>
internal sealed class WindowsFirewall(ICliRunner runner)
{
	/// <summary>The first port a relay may listen on.</summary>
	public const int FirstPort = 42800;

	/// <summary>How many ports the relays share.</summary>
	public const int PortCount = 100;

	private const string Executable = "powershell.exe";

	/// <summary>
	/// Adds the inbound allow rule of a NAT subnet unless it exists: TCP, from that subnet, to the gateway address of the
	/// host, on the ports of the relays.
	/// </summary>
	/// <param name="gateway">The address of the host on the network.</param>
	/// <param name="subnet">The subnet of the network.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	/// <exception cref="InvalidOperationException">The rule is missing and could not be added.</exception>
	public async Task AllowAsync(IPAddress gateway, IPNetwork subnet, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(gateway);

		// A rule for 0.0.0.0/0 matches no address: Windows stores it as the single address 0.0.0.0.
		ArgumentOutOfRangeException.ThrowIfZero(subnet.PrefixLength, nameof(subnet));

		// Both values are parsed addresses, so neither can add to the command.
		string name = string.Create(CultureInfo.InvariantCulture, $"GoldBull.Berth-NAT-{subnet.BaseAddress}-{subnet.PrefixLength}");
		string add = string.Create(CultureInfo.InvariantCulture, $"New-NetFirewallRule -Name '{name}' -DisplayName '{name}' -Direction Inbound -Action Allow -Protocol TCP -LocalAddress {gateway} -RemoteAddress {subnet} -LocalPort {FirstPort}-{FirstPort + PortCount - 1}");
		string script = $"$ErrorActionPreference='Stop'; if (-not (Get-NetFirewallRule -Name '{name}' -ErrorAction SilentlyContinue)) {{ {add} | Out-Null }}";

		CliResult result;

		try
		{
			result = await runner.CaptureAsync(new CliCommand(Executable, ["-NoProfile", "-NonInteractive", "-Command", script]), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Win32Exception exception)
		{
			throw new InvalidOperationException(Explain(add, $"{Executable} could not be started."), exception);
		}

		if (result.ExitCode != 0)
		{
			throw new InvalidOperationException(Explain(add, result.ErrorText.ReplaceLineEndings(" ").Trim()));
		}
	}

	private static string Explain(string add, string reason)
		=> $"A Windows container needs a service of a Linux container, which takes an inbound firewall rule that could not be added: {reason} Run this once in an elevated PowerShell, or run the tests elevated: {add}";
}
