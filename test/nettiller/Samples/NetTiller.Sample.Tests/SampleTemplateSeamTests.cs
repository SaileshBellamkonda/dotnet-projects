// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The template provider of the sample, through the real client: a command of the sample platform is parsed into a record by the template that the sample adds, next to the bundled templates of the host.
/// </summary>
public sealed class SampleTemplateSeamTests
{
	private static readonly CommandOptions _parse = new() { ParseOutput = true };

	[Fact]
	public async Task SendCommand_WithParseOutput_ReturnsTheRecordOfTheTemplateOfTheSample()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show version", _parse, SampleHost.Ct);

		Assert.Null(result.ParseError);
		ParsedRecord record = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<ParsedRecord>>(result.Parsed));
		Assert.Equal("1.0", record.Values["version"]);
		Assert.Equal("3 days", record.Values["uptime"]);
	}

	[Fact]
	public async Task SendCommand_WithoutParseOutput_ReturnsTheTextAndNoRecord()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show version", cancellationToken: SampleHost.Ct);

		Assert.Null(result.Parsed);
		Assert.Null(result.ParseError);
		Assert.Equal(["Loopback OS 1.0", "Uptime: 3 days"], result.Output.ReplaceLineEndings("\n").Split('\n'));
	}

	[Fact]
	public async Task SendCommand_WithParseOutputForACommandNoTemplateCovers_ReportsThatInTheResult()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", _parse, SampleHost.Ct);

		Assert.Null(result.Parsed);
		Assert.False(string.IsNullOrWhiteSpace(result.ParseError));
		Assert.Equal("12:00:00", result.Output.Trim());
	}

	[Fact]
	public async Task SendCommand_WithParseOutputThatDoesNotLookLikeTheTemplate_ReportsThatInTheResult()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show version", "something else entirely");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show version", _parse, SampleHost.Ct);

		Assert.Null(result.Parsed);
		Assert.False(string.IsNullOrWhiteSpace(result.ParseError));
	}

	[Fact]
	public void GetTemplatePlatforms_ForTheDeviceTypeOfTheSample_NamesThePlatformTheCatalogOfTheSampleUses()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		IReadOnlyList<string> platforms = provider.GetRequiredService<DeviceDriverRegistry>().Resolve(SampleNames.DEVICE_TYPE).GetTemplatePlatforms(SampleNames.DEVICE_TYPE);

		Assert.Equal(["loopback"], platforms);
	}

	[Fact]
	public void GetRequiredService_ForTheClient_WithoutTheTemplateSourcesOfTheHost_FailsAndSaysWhatToCall()
	{
		// The sample adds a provider, but the sources that it joins are the host's choice: no verb of the sample calls UseTextExtractTemplates, because a later call replaces the sources of an earlier one. The sample states that a template engine is required.
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().AddSampleParts(new SampleParts());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		Assert.Contains("'textextract' of the seam 'template-engine' is required", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendCommand_ThroughAKeyedDomain_ParsesWithTheTemplateOfTheSample()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show version", "Loopback OS 2.5\nUptime: 1 day");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		CommandResult result = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(SampleHost.Target(), "show version", _parse, SampleHost.Ct);

		ParsedRecord record = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<ParsedRecord>>(result.Parsed));
		Assert.Equal("2.5", record.Values["version"]);
	}
}
