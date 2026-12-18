// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these tests are of it.

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests the types of the neutral channel contract: what the factories and <see cref="DeviceChannelRequest.Validate"/> accept,
/// what the text of a request shows, the fixed numbers of the kinds and the experimental mark.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceChannelContractTypesTests
{
	[Fact]
	public void TheNumbersOfTheKinds_AreFixed()
	{
		Assert.Equal(0, (int)DeviceChannelKind.Command);
		Assert.Equal(1, (int)DeviceChannelKind.Service);
		Assert.Equal(2, (int)DeviceChannelKind.Forward);
		Assert.Equal(3, Enum.GetValues<DeviceChannelKind>().Length);
	}

	[Fact]
	public void TheFactories_SetTheKindAndTheValue()
	{
		Assert.Equal((DeviceChannelKind.Command, "show clock"), Parts(DeviceChannelRequest.ForCommand("show clock")));
		Assert.Equal((DeviceChannelKind.Service, "example"), Parts(DeviceChannelRequest.ForService("example")));
		Assert.Equal((DeviceChannelKind.Forward, "device.example.test:830"), Parts(DeviceChannelRequest.ForForward("device.example.test", 830)));
		Assert.Null(DeviceChannelRequest.ForCommand("show clock").MaxBufferedBytes);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public void TheFactories_RefuseABlankValue(string? value)
	{
		_ = Assert.ThrowsAny<ArgumentException>(() => DeviceChannelRequest.ForCommand(value!));
		_ = Assert.ThrowsAny<ArgumentException>(() => DeviceChannelRequest.ForService(value!));
		_ = Assert.ThrowsAny<ArgumentException>(() => DeviceChannelRequest.ForForward(value!, 80));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public void ForForward_RefusesAPortOutOfRange(int port) =>
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => DeviceChannelRequest.ForForward("device.example.test", port));

	[Theory]
	[InlineData(1)]
	[InlineData(65535)]
	public void ForForward_AcceptsTheEndsOfTheRange(int port) =>
		Assert.Empty(DeviceChannelRequest.ForForward("2001:db8::1", port).Validate());

	[Theory]
	[InlineData(DeviceChannelKind.Command, " ", null)]
	[InlineData(DeviceChannelKind.Command, "show clock", 0)]
	[InlineData(DeviceChannelKind.Command, "show clock", -1)]
	[InlineData(DeviceChannelKind.Forward, "no-port", null)]
	[InlineData(DeviceChannelKind.Forward, ":80", null)]
	[InlineData(DeviceChannelKind.Forward, "host:0", null)]
	[InlineData(DeviceChannelKind.Forward, "host:65536", null)]
	[InlineData(DeviceChannelKind.Forward, "host:http", null)]
	[InlineData((DeviceChannelKind)7, "value", null)]
	public void Validate_ReportsARequestThatCannotBeOpened(DeviceChannelKind kind, string value, int? maxBufferedBytes)
	{
		DeviceChannelRequest request = new() { Kind = kind, Value = value, MaxBufferedBytes = maxBufferedBytes };

		Assert.Single(request.Validate());
	}

	[Fact]
	public void TheTextOfARequest_HoldsNothingOfItsValue()
	{
		string text = DeviceChannelRequest.ForCommand("enable secret hunter2").ToString();

		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
		Assert.Contains(nameof(DeviceChannelKind.Command), text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(typeof(DeviceChannelKind))]
	[InlineData(typeof(DeviceChannelRequest))]
	[InlineData(typeof(DeviceChannelCapabilities))]
	[InlineData(typeof(DeviceChannelExit))]
	[InlineData(typeof(IDeviceChannel))]
	[InlineData(typeof(IDeviceChannelProvider))]
	public void EveryTypeOfTheContract_IsExperimental(Type type) =>
		Assert.Equal("GBNP0005", type.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId);

	private static (DeviceChannelKind Kind, string Value) Parts(DeviceChannelRequest request) => (request.Kind, request.Value);
}
