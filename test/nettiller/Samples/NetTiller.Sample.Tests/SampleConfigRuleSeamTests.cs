// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The line rules of the sample, through the real client: the line that the device rewrites on every read is not part of the hash of a snapshot, and the line that carries a secret is masked in the text of a snapshot while the hash
/// still covers it.
/// </summary>
public sealed class SampleConfigRuleSeamTests
{
	private const string RETRIEVAL_COMMAND = "show running-config";

	private const string CLOCK_LINE_ONE = "! loopback-clock 1001";

	private const string CLOCK_LINE_TWO = "! loopback-clock 2002";

	private static string Config(string clockLine, string hostname = "loopback", string token = "tok-111") => $"hostname {hostname}\n{clockLine}\nloopback-token {token}\ninterface lo0\nend";

	private static async Task<ConfigSnapshot> ReadAsync(SampleParts sample, ServiceProvider provider, string config)
	{
		_ = sample.Device.Respond(RETRIEVAL_COMMAND, config);
		return await SampleHost.Client(provider).GetConfigAsync(SampleHost.Target(), ConfigSource.Running, SampleHost.Ct);
	}

	[Fact]
	public async Task GetConfig_TwoReadsThatDifferOnlyInTheVolatileLine_HaveOneHash()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ConfigSnapshot first = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE));
		ConfigSnapshot second = await ReadAsync(sample, provider, Config(CLOCK_LINE_TWO));

		Assert.Equal(first.Sha256, second.Sha256);
		Assert.Contains(CLOCK_LINE_ONE, first.Text, StringComparison.Ordinal);
		Assert.Contains(CLOCK_LINE_TWO, second.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetConfig_TwoReadsThatDifferInAStableLine_HaveTwoHashes()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ConfigSnapshot first = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE, hostname: "loopback"));
		ConfigSnapshot second = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE, hostname: "loopback-2"));

		Assert.NotEqual(first.Sha256, second.Sha256);
	}

	[Fact]
	public async Task GetConfig_WithASecretLine_MasksTheSecretInTheText_AndKeepsItInTheHash()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ConfigSnapshot first = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE, token: "tok-111"));
		ConfigSnapshot second = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE, token: "tok-222"));

		Assert.True(first.IsRedacted);
		Assert.DoesNotContain("tok-111", first.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("tok-222", second.Text, StringComparison.Ordinal);
		Assert.Contains("loopback-token", first.Text, StringComparison.Ordinal);
		Assert.Contains("hostname loopback", first.Text, StringComparison.Ordinal);
		Assert.NotEqual(first.Sha256, second.Sha256);
	}

	[Theory]
	[InlineData(" ")]
	[InlineData("\t")]
	[InlineData("  \t ")]
	public async Task GetConfig_WithASecretLineThatEndsInWhiteSpace_MasksTheSecretAllTheSame(string padding)
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ConfigSnapshot snapshot = await ReadAsync(sample, provider, Config(CLOCK_LINE_ONE, token: "tok-333" + padding));

		Assert.True(snapshot.IsRedacted);
		Assert.DoesNotContain("tok-333", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("loopback-token", snapshot.Text, StringComparison.Ordinal);
	}

	[Fact]
	public void IsVolatileLine_OnTheNormalizerOfTheHost_KnowsTheLineOfTheSampleForItsDeviceTypeOnly()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		Assert.False(new ConfigNormalizer().IsVolatileLine(CLOCK_LINE_ONE, SampleNames.DEVICE_TYPE));
		Assert.True(normalizer.IsVolatileLine(CLOCK_LINE_ONE, SampleNames.DEVICE_TYPE));
		Assert.True(normalizer.IsVolatileLine(CLOCK_LINE_ONE, SampleNames.DEVICE_TYPE.ToUpperInvariant()));
		Assert.False(normalizer.IsVolatileLine(CLOCK_LINE_ONE, "cisco_ios"));
		Assert.False(normalizer.IsVolatileLine(CLOCK_LINE_ONE));
		Assert.False(normalizer.IsVolatileLine("hostname loopback", SampleNames.DEVICE_TYPE));
	}

	[Fact]
	public async Task GetConfig_WithTheSampleInTwoCredentialDomains_AppliesTheRulesInBoth()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient lab = provider.GetRequiredKeyedService<INetTillerClient>("lab");
		_ = sample.Device.Respond(RETRIEVAL_COMMAND, Config(CLOCK_LINE_ONE));
		ConfigSnapshot viaDefault = await SampleHost.Client(provider).GetConfigAsync(SampleHost.Target(), ConfigSource.Running, SampleHost.Ct);
		_ = sample.Device.Respond(RETRIEVAL_COMMAND, Config(CLOCK_LINE_TWO));

		ConfigSnapshot viaLab = await lab.GetConfigAsync(SampleHost.Target(), ConfigSource.Running, SampleHost.Ct);

		Assert.Equal(viaDefault.Sha256, viaLab.Sha256);
		Assert.DoesNotContain("tok-111", viaLab.Text, StringComparison.Ordinal);
	}
}
