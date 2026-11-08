// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// Commands over a real socket: the Telnet protocol logs in to the scripted device (the platform description of the device type drives the login, the setup and the prompt), a command
/// makes a full round trip, several commands share one session, the output goes through the legacy parser, a probe reports data, a refused login surfaces as a classified failure,
/// and the second credential domain takes its credentials from a provider, pools its session and reuses it.
/// </summary>
internal static class CommandsStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("commands");
		INetTillerClient client = host.DefaultClient();
		DeviceTarget target = new(ScriptedTelnetDevice.Host, host.DefaultDevice.Port, "cisco_ios");

		CommandResult version = await client.SendCommandAsync(target, "show version", cancellationToken: cancellationToken);
		string[] lines = version.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		SmokeOutput.Fact("command", version.Command);
		SmokeOutput.Fact("prompt", version.Prompt ?? "(none)");
		SmokeOutput.Fact("output lines", SmokeOutput.Number(lines.Length));
		SmokeOutput.Fact("first line", lines[0]);
		SmokeOutput.Check("the output carries the version and neither the echo nor the prompt", version.Output.Contains("Version 15.9(3)M", StringComparison.Ordinal)
			&& !version.Output.Contains("show version", StringComparison.Ordinal)
			&& !version.Output.Contains("lab-r1#", StringComparison.Ordinal));

		CommandResult parsed = await client.SendCommandAsync(target, "show version", new CommandOptions { ParseOutput = true }, cancellationToken);
		SmokeOutput.Fact("parsed records", SmokeOutput.Number(parsed.Parsed?.Count ?? 0));
		SmokeOutput.Fact("parsed lines", parsed.Parsed is [{ } record] && record.Values.TryGetValue("lines", out string? count) ? count : "(none)");

		IReadOnlyList<CommandResult> several = await client.SendCommandsAsync(target, ["show version", "terminal length 0"], cancellationToken: cancellationToken);
		SmokeOutput.Fact("commands in one session", SmokeOutput.Number(several.Count));

		DeviceProbeResult probe = await client.TestConnectionAsync(target, cancellationToken);
		SmokeOutput.Fact("probe connected", SmokeOutput.YesNo(probe.Connected));
		SmokeOutput.Fact("probe prompt", probe.Prompt ?? "(none)");
		SmokeOutput.Fact("probe device type", probe.DeviceType ?? "(none)");

		DeviceTarget wrongPassword = target with { Credentials = new DeviceCredentials("admin", "not-the-password") };
		DeviceProbeResult refused = await client.TestConnectionAsync(wrongPassword, cancellationToken);
		SmokeOutput.Fact("refused login connected", SmokeOutput.YesNo(refused.Connected));
		SmokeOutput.Fact("refused login kind", refused.ErrorKind ?? "(none)");
		SmokeOutput.Fact("refused login error", refused.Error ?? "(none)");
		SmokeOutput.Check("the refused password does not appear in the result", !(refused.Error ?? string.Empty).Contains("not-the-password", StringComparison.Ordinal));

		try
		{
			_ = await client.SendCommandAsync(target with { DeviceType = "smoke_unknown" }, "show version", cancellationToken: cancellationToken);
			SmokeOutput.Fail("a made-up device type was accepted");
		}
		catch (DeviceUnsupportedException ex)
		{
			SmokeOutput.Fact("unsupported device type", ex.FailureKind.ToString());
		}

		INetTillerClient lab = host.LabClient();
		DeviceTarget labTarget = new(ScriptedTelnetDevice.Host, host.LabDevice.Port, "cisco_ios");
		CommandResult first = await lab.SendCommandAsync(labTarget, "show version", cancellationToken: cancellationToken);
		CommandResult second = await lab.SendCommandAsync(labTarget, "show version", cancellationToken: cancellationToken);
		SmokeOutput.Fact("lab outputs equal", SmokeOutput.YesNo(string.Equals(first.Output, second.Output, StringComparison.Ordinal)));
		SmokeOutput.Fact("lab logins", string.Join(',', host.LabDevice.Logins));
		SmokeOutput.Check("the pooled session of the lab domain served both calls with one login", host.LabDevice.Logins.Count == 1);

		SmokeOutput.Fact("default logins", string.Join(',', host.DefaultDevice.Logins.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
		SmokeOutput.Fact("operations seen by the filter", string.Join(',', CountingFilter.Counts.OrderBy(static pair => (int)pair.Key).Select(static pair => pair.Key + "=" + pair.Value)));
		SmokeOutput.Check("the filter saw commands and probes", CountingFilter.Counts.ContainsKey(DeviceOperationKind.SendCommand) && CountingFilter.Counts.ContainsKey(DeviceOperationKind.TestConnection));
	}
}
