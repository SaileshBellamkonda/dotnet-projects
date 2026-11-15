// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The sample through the real client: a host adds the sample, with no option set, and sends a command to the device type of the sample, which the client opens over the sample transport, logs in to as to a shell,
/// and closes. Selecting the sample transport with its verb is the consent to use it.
/// </summary>
public sealed class SampleClientEndToEndTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target(int? port = 4000) => new("loopback.example.com", Port: port, DeviceType: SampleNames.DEVICE_TYPE);

	private static ServiceProvider Build(SampleParts sample)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		return services.BuildServiceProvider();
	}

	[Fact]
	public async Task SendCommand_WithNoOptionSet_ReturnsTheOutputOfTheDevice_AndClosesTheSession()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days");
		using ServiceProvider provider = Build(sample);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		CommandResult result = await client.SendCommandAsync(Target(), "show version", cancellationToken: Ct);

		Assert.Equal("show version", result.Command);
		Assert.Equal(["Loopback OS 1.0", "Uptime: 3 days"], result.Output.ReplaceLineEndings("\n").Split('\n'));
		Assert.DoesNotContain("show version", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(sample.Device.Prompt!.Trim(), result.Output, StringComparison.Ordinal);
		Assert.Equal(1, sample.Device.Connections);
		Assert.Equal(0, sample.Device.OpenConnections);
		Assert.Contains("show version", sample.Device.Commands);
	}

	[Fact]
	public async Task SendCommand_ToACommandNobodyScripted_ReturnsTheRefusalOfTheDevice()
	{
		SampleParts sample = new();
		using ServiceProvider provider = Build(sample);

		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show nothing", cancellationToken: Ct);

		Assert.Equal(LoopbackDevice.UNKNOWN_COMMAND_OUTPUT, result.Output.Trim());
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	[Fact]
	public async Task SendCommand_TwiceOnTheClient_OpensAndClosesASessionEachTime()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = Build(sample);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		CommandResult first = await client.SendCommandAsync(Target(), "show clock", cancellationToken: Ct);
		CommandResult second = await client.SendCommandAsync(Target(), "show clock", cancellationToken: Ct);

		Assert.Equal("12:00:00", first.Output.Trim());
		Assert.Equal("12:00:00", second.Output.Trim());
		Assert.Equal(2, sample.Device.Connections);
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	[Fact]
	public async Task SendCommand_WithoutAPort_IsRefusedByTheClient_BeforeAnythingIsOpened()
	{
		SampleParts sample = new();
		using ServiceProvider provider = Build(sample);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(port: null), "show version", cancellationToken: Ct));

		Assert.Contains("no default port", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, sample.Device.Connections);
	}

	/// <summary>
	/// Verifies that the session protocol replaces: a second selection of the sample transport with another device, made on the same credential domain, selects the device of the second call, because a domain has one session
	/// protocol, and the first device is never connected to.
	/// </summary>
	[Fact]
	public async Task UseSampleProtocol_AfterAddSample_WithAnotherDevice_ServesFromTheDeviceOfTheLast()
	{
		SampleParts first = new();
		LoopbackDevice second = new();
		_ = first.Device.Respond("show clock", "12:00:00");
		_ = second.Respond("show clock", "13:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(first).UseSampleProtocol(second);
		using ServiceProvider provider = services.BuildServiceProvider();

		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show clock", cancellationToken: Ct);

		Assert.Equal("13:00:00", result.Output.Trim());
		Assert.Equal(0, first.Device.Connections);
		Assert.Equal(1, second.Connections);
	}

	[Fact]
	public async Task SendCommand_ThroughAKeyedDomain_UsesTheSampleOfThatDomain()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		CommandResult result = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target(), "show clock", cancellationToken: Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(0, sample.Device.OpenConnections);
	}
}
