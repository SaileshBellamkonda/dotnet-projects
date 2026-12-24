// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Captures over the real client, for reads that stop before the end of the configuration. The client has to fail such a read: a part of a configuration that was
/// stored would be reported later as a change of the device.
/// </summary>
public sealed partial class ConfigArchiverTests
{
	// A configuration up to the middle of an interface line: what a read that was cut off has received.
	private const string PARTIAL_REPLY = "Building configuration...\r\n\r\nhostname edge-1\r\nsnmp-server community Branch-Read-7 RO\r\ninterface GigabitEth";

	private const string WHOLE_REPLY = PARTIAL_REPLY + "ernet0/1\r\n description uplink\r\nend\r\n" + ScriptedConfigTransport.PROMPT;

	[Fact]
	public async Task CaptureAsync_OverTheClient_OfAWholeRead_StoresAVersion()
	{
		// Arrange: the control of the cut-off tests below, with the same device and the whole reply.
		(ServiceProvider services, ScriptedConfigTransport transport) = Device(WHOLE_REPLY, closeAfterReply: false);
		await using ServiceProvider owned = services;

		// Act
		_ = await NewArchiver().CaptureAsync(services.GetRequiredService<INetTillerClient>(), Target("cisco_ios"), cancellationToken: Ct);

		// Assert
		Assert.Contains("description uplink", Assert.Single(_store.Added).Text, StringComparison.Ordinal);
		Assert.DoesNotContain(transport.Writes, static line => line.StartsWith("conf", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true, typeof(DeviceReadException))]
	[InlineData(false, typeof(DeviceReadTimeoutException))]
	public async Task CaptureAsync_OverTheClient_OfAReadThatStopsEarly_StoresNothing(bool closeAfterReply, Type failure)
	{
		// Arrange
		(ServiceProvider services, ScriptedConfigTransport transport) = Device(PARTIAL_REPLY, closeAfterReply);
		await using ServiceProvider owned = services;

		// Act
		Exception? exception = await Record.ExceptionAsync(
			() => NewArchiver().CaptureAsync(services.GetRequiredService<INetTillerClient>(), Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.IsType(failure, exception);
		Assert.Empty(_store.Added);
		Assert.DoesNotContain(transport.Writes, static line => line.StartsWith("conf", StringComparison.Ordinal));
	}

	[Fact]
	public async Task CaptureAsync_OverTheClient_OfAReadOverTheOutputLimit_StoresNothing()
	{
		// Arrange
		(ServiceProvider services, ScriptedConfigTransport _) = Device(WHOLE_REPLY, closeAfterReply: false, maxOutput: 100);
		await using ServiceProvider owned = services;

		// Act
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(
			() => NewArchiver().CaptureAsync(services.GetRequiredService<INetTillerClient>(), Target("cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.Empty(_store.Added);
	}

	private static (ServiceProvider Services, ScriptedConfigTransport Transport) Device(string reply, bool closeAfterReply, int? maxOutput = null)
	{
		ManualTimeProvider time = new();
		ScriptedConfigTransport transport = new(time, reply, closeAfterReply);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddNetTiller(options =>
			{
				if (maxOutput is { } limit)
				{
					options.MaxBufferedOutputLength = limit;
				}
			})
			.UseCustomProtocol("GoldBull.NetTiller.Management.Archive.Tests", FakeDeviceProtocol.Descriptor, transport)
			.ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver());

		return (services.BuildServiceProvider(), transport);
	}
}
