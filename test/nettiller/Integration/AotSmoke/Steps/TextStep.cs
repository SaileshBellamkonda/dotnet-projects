// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The text utilities without a connection: the redaction rules of several vendors' shapes (the generated and runtime-built regular expressions, with timeouts), the normalizer of the host (which holds the rules of the
/// driver packages) that drops volatile lines, the hash of the normalized text and the check of a hash.
/// </summary>
internal static class TextStep
{
	private const string SAMPLE =
		"! Last configuration change at 10:11:12 UTC Mon Jan 1 2024\n"
		+ "username ops password Zx9-Secret-Pw\n"
		+ "snmp-server community Public-String RW\n"
		+ "tacacs-server key 7 09B2F4A0C1D7\n"
		+ "set system root-authentication encrypted-password \"$6$abcdefgh$ZXCVBNMASDFGHJKLQWERTYUIOP\"\n"
		+ "url https://deploy:Hunter2-Pw@repo.example.net/path\n"
		+ "-----BEGIN RSA PRIVATE KEY-----\n"
		+ "MIIBOgIBAAJBAKj34GkxFhD90vcNLYLInFEX6Ppy1tPf9Cnzj4p4WGeKLs1Pt8Qu\n"
		+ "-----END RSA PRIVATE KEY-----\n"
		+ "interface GigabitEthernet0/1\n"
		+ " description uplink\n";

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("text");
		string redacted = ConfigRedactor.Redact(SAMPLE, [@"^\s*description uplink$"]);
		foreach (string line in redacted.Split('\n'))
		{
			SmokeOutput.Line("| " + line.TrimEnd());
		}

		SmokeOutput.Check("the secrets of every shape are masked", !redacted.Contains("Zx9-Secret-Pw", StringComparison.Ordinal)
			&& !redacted.Contains("Public-String", StringComparison.Ordinal)
			&& !redacted.Contains("09B2F4A0C1D7", StringComparison.Ordinal)
			&& !redacted.Contains("ZXCVBNMASDFGHJKLQWERTYUIOP", StringComparison.Ordinal)
			&& !redacted.Contains("Hunter2-Pw", StringComparison.Ordinal)
			&& !redacted.Contains("MIIBOgIBAAJBAKj34GkxFhD90vcNLYLInFEX6Ppy1tPf9Cnzj4p4WGeKLs1Pt8Qu", StringComparison.Ordinal));
		SmokeOutput.Check("redacting twice changes nothing", string.Equals(redacted, ConfigRedactor.Redact(redacted), StringComparison.Ordinal));

		ConfigNormalizer normalizer = host.Provider.GetRequiredService<ConfigNormalizer>();
		string normalized = normalizer.Normalize(SAMPLE, "cisco_ios");
		SmokeOutput.Fact("normalized lines", SmokeOutput.Number(normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length));
		SmokeOutput.Check("the volatile line is dropped", !normalized.Contains("Last configuration change", StringComparison.Ordinal));
		SmokeOutput.Check("the volatile line is recognised", normalizer.IsVolatileLine("! Last configuration change at 10:11:12 UTC Mon Jan 1 2024", "cisco_ios"));

		string hash = ConfigHash.ComputeNormalized(SAMPLE, "cisco_ios", normalizer);
		SmokeOutput.Fact("normalized hash", hash);
		SmokeOutput.Check("equal text has an equal hash", ConfigHash.AreEqual(hash, ConfigHash.ComputeNormalized(SAMPLE.Replace("10:11:12", "23:59:59", StringComparison.Ordinal), "cisco_ios", normalizer)));
		return Task.CompletedTask;
	}
}
