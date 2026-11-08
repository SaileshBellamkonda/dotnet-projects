// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// Configuration: retrieval through the platform description, redaction of the secrets of several shapes (built-in rules and an extra pattern from the options), the plain hash and the
/// keyed hash, sending configuration commands through the configuration mode, and the difference between two snapshots.
/// </summary>
internal static class ConfigStep
{
	private static readonly byte[] _hashKey = Encoding.ASCII.GetBytes("smoke-hash-key-0123456789");

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("config");
		INetTillerClient client = host.DefaultClient();
		DeviceTarget target = new(ScriptedTelnetDevice.Host, host.DefaultDevice.Port, "cisco_ios");
		ConfigNormalizer normalizer = host.Provider.GetRequiredService<ConfigNormalizer>();

		ConfigSnapshot snapshot = await client.GetConfigAsync(target, ConfigSource.Running, cancellationToken);
		SmokeOutput.Fact("snapshot device type", snapshot.DeviceType);
		SmokeOutput.Fact("snapshot source", snapshot.Source.ToString());
		SmokeOutput.Fact("snapshot redacted", SmokeOutput.YesNo(snapshot.IsRedacted));
		SmokeOutput.Fact("snapshot keyed", SmokeOutput.YesNo(snapshot.IsKeyedHash));
		SmokeOutput.Fact("snapshot hash", snapshot.Sha256);
		foreach (string line in snapshot.Text.Split('\n'))
		{
			SmokeOutput.Line("| " + line.TrimEnd());
		}

		SmokeOutput.Check("no secret survives the redaction", !snapshot.Text.Contains("Sm0keCommunity", StringComparison.Ordinal)
			&& !snapshot.Text.Contains("Qm4zTb8LcWn2PdYe6RjXa1", StringComparison.Ordinal)
			&& !snapshot.Text.Contains("smokeSmokeSmoke", StringComparison.Ordinal)
			&& !snapshot.Text.Contains("0861A0D55422", StringComparison.Ordinal)
			&& !snapshot.Text.Contains("192.0.2.123", StringComparison.Ordinal));
		SmokeOutput.Check("the plain hash covers the unredacted text", string.Equals(snapshot.Sha256, ConfigHash.ComputeNormalized(ScriptedTelnetDevice.RUNNING_CONFIG_TEXT, "cisco_ios", normalizer), StringComparison.Ordinal));

		ConfigSnapshot keyed = await client.GetConfigAsync(target, ConfigSource.Running, new ConfigRetrievalOptions { KeyedHash = true, HashKey = _hashKey }, cancellationToken);
		SmokeOutput.Fact("keyed hash", keyed.Sha256);
		SmokeOutput.Check("the keyed hash is a keyed hash of the same text", keyed.IsKeyedHash
			&& !string.Equals(keyed.Sha256, snapshot.Sha256, StringComparison.Ordinal)
			&& string.Equals(keyed.Sha256, ConfigHash.ComputeKeyedNormalized(ScriptedTelnetDevice.RUNNING_CONFIG_TEXT, _hashKey, "cisco_ios", normalizer), StringComparison.Ordinal)
			&& string.Equals(keyed.Text, snapshot.Text, StringComparison.Ordinal));

		ConfigResult sent = await client.SendConfigAsync(target, ["interface Loopback1", "description smoke test"], cancellationToken: cancellationToken);
		SmokeOutput.Fact("config error detected", SmokeOutput.YesNo(sent.ErrorDetected));
		SmokeOutput.Fact("config saved", SmokeOutput.YesNo(sent.Saved));
		SmokeOutput.Check("the device received the configuration commands inside the configuration mode", host.DefaultDevice.Commands.Contains("configure terminal", StringComparer.Ordinal)
			&& host.DefaultDevice.Commands.Contains("description smoke test", StringComparer.Ordinal)
			&& host.DefaultDevice.Commands.Contains("end", StringComparer.Ordinal));

		string changed = ScriptedTelnetDevice.RUNNING_CONFIG_TEXT.Replace(" ip address 192.0.2.1 255.255.255.255", " ip address 192.0.2.9 255.255.255.255", StringComparison.Ordinal);
		ConfigDiffResult diff = ConfigDiff.Compare(ScriptedTelnetDevice.RUNNING_CONFIG_TEXT, changed, new ConfigDiffOptions { ContextLines = 1 });
		SmokeOutput.Fact("diff equal", SmokeOutput.YesNo(diff.AreEqual));
		SmokeOutput.Fact("diff added", SmokeOutput.Number(diff.AddedCount));
		SmokeOutput.Fact("diff removed", SmokeOutput.Number(diff.RemovedCount));
		foreach (string line in diff.ToUnifiedDiff("running", "candidate").Split('\n'))
		{
			SmokeOutput.Line("> " + line.TrimEnd());
		}
	}
}
