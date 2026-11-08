// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// Device type detection: the detector opens a session on the generic platform of a device that needs no login (the scripted device in its terminal-server form), sends the read-only
/// probe commands of the registered platforms and scores the answers against their signatures.
/// </summary>
internal static class DetectStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("detect");
		using ScriptedTelnetDevice open = new(requiresLogin: false);
		DeviceTarget target = new(ScriptedTelnetDevice.Host, open.Port, "cisco_ios");
		DeviceTypeDetectionOptions options = new() { QuietPeriod = TimeSpan.FromMilliseconds(150), ProbeTimeout = TimeSpan.FromSeconds(10), TotalTimeout = TimeSpan.FromSeconds(60) };

		DeviceTypeDetectionResult hinted = await host.DefaultClient().DetectDeviceTypeAsync(target, options, cancellationToken);
		SmokeOutput.Fact("best match", hinted.BestMatch ?? "(none)");
		SmokeOutput.Fact("best accuracy", SmokeOutput.Number(hinted.BestAccuracy));
		SmokeOutput.Fact("candidates", string.Join(',', hinted.Candidates.Select(static match => match.DeviceType + ":" + SmokeOutput.Number(match.Accuracy))));
		SmokeOutput.Fact("tie", SmokeOutput.YesNo(hinted.IsTie));
		SmokeOutput.Check("the hinted detection finds the platform", string.Equals(hinted.BestMatch, "cisco_ios", StringComparison.Ordinal));

		DeviceTypeDetectionResult unhinted = await host.DefaultClient().DetectDeviceTypeAsync(target with { DeviceType = "generic" }, options, cancellationToken);
		SmokeOutput.Fact("unhinted best match", unhinted.BestMatch ?? "(none)");
		SmokeOutput.Check("the unhinted detection finds the same platform", string.Equals(unhinted.BestMatch, hinted.BestMatch, StringComparison.Ordinal));
		SmokeOutput.Check("the detector sent read-only commands", open.Commands.All(static command => command.StartsWith("show ", StringComparison.Ordinal) || command.StartsWith("terminal ", StringComparison.Ordinal) || command.StartsWith("uname", StringComparison.Ordinal)));
	}
}
