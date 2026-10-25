// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The platform name that the drivers of the registry hand to the parser, for the aliases and families whose parser platform differs from their device type.
/// </summary>
public sealed partial class NetTillerParsePlatformTests
{
	/// <summary>
	/// Verifies that the aliases whose parser platform differs from their device type reach the parser under the platform of their driver,
	/// exactly as a Core session does.
	/// </summary>
	/// <param name="deviceType">The configured device type.</param>
	/// <param name="expectedPlatform">The platform the parser must receive.</param>
	[Theory]
	[InlineData("juniper", "juniper_junos")]
	[InlineData("juniper_junos", "juniper_junos")]
	[InlineData("JUNIPER", "juniper_junos")]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8")]
	[InlineData("  huawei  ", "huawei_vrp")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("cisco_nxos", "cisco_nxos")]
	[InlineData("cisco_xr", "cisco_xr")]
	[InlineData("arista_eos", "arista_eos")]
	[InlineData("paloalto_panos", "paloalto_panos")]
	[InlineData("linux", "linux")]
	[InlineData("frr", "frr")]
	[InlineData("nokia_srl", "nokia_srl")]
	[InlineData("mikrotik_routeros", "mikrotik_routeros")]
	public async Task SendCommandV2Async_ParseOutput_PassesThePlatformOfTheDriver(string deviceType, string expectedPlatform)
	{
		// Arrange
		Assert.True(AllDrivers.Registry.IsSupported(deviceType), $"The driver registry holds no driver for {deviceType}, so the parser would get the device type as it is and not the platform of a driver.");
		(NetTillerCommandActivities activities, FakeCliOutputParser parser) = Create(deviceType);

		// Act
		DeviceCommandResultV2 result = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }).ConfigureAwait(true);

		// Assert
		(string platform, string command, _, string? template) = Assert.Single(parser.Calls);
		Assert.Equal(expectedPlatform, platform);
		Assert.Equal("show version", command);
		Assert.Null(template);
		Assert.NotNull(result.Parsed);
		Assert.True(result.IsSuccess());
	}

	/// <summary>
	/// Verifies that ReturnParsedOnly (which implies parsing) uses the platform of the driver as well.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ReturnParsedOnly_PassesThePlatformOfTheDriver()
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeCliOutputParser parser) = Create("huawei");

		// Act
		await activities.SendCommandV2Async(new DeviceCommandRequestV2("display version") { Options = DeviceCommandOptions.ReturnParsedOnly }).ConfigureAwait(true);

		// Assert
		Assert.Equal("huawei_vrp", Assert.Single(parser.Calls).Platform);
	}

	/// <summary>
	/// Verifies that every command of a batch is parsed with the platform of the driver, and that a request that asks for no parsing never calls the parser.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ParseOutput_PassesThePlatformOfTheDriverForEveryCommand()
	{
		// Arrange
		(NetTillerCommandActivities activities, FakeCliOutputParser parser) = Create("juniper");

		// Act
		DeviceCommandBatchResultV2 parsedBatch = await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show interfaces terse"]) { Options = DeviceCommandOptions.ParseOutput }).ConfigureAwait(true);
		int callsAfterParsedBatch = parser.Calls.Count;
		await activities.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"])).ConfigureAwait(true);

		// Assert
		Assert.True(parsedBatch.Completed);
		Assert.Equal(2, callsAfterParsedBatch);
		Assert.All(parser.Calls, call => Assert.Equal("juniper_junos", call.Platform));
		Assert.Equal(["show version", "show interfaces terse"], parser.Calls.Select(static call => call.Command));
		Assert.Equal(callsAfterParsedBatch, parser.Calls.Count);
	}
}
