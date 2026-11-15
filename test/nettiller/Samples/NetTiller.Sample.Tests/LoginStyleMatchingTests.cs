// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using static GoldBull.NetTiller.Sample.SampleTestSupport;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Tests that a built-in driver accepts a session protocol it has never heard of by the way the protocol logs in, and not by the name of the protocol: a protocol that authenticates in the transport is accepted by a platform that
/// accepts that login style, a protocol whose login is a dialog in the session only by a platform that accepts the dialog, and a login style that is no style is never taken for the one of the transport. The session is opened over the
/// loopback device of the sample, which shows the prompt of whatever platform the test names.
/// </summary>
public sealed class LoginStyleMatchingTests
{
	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private const string CISCO_PROMPT = "router#";

	private const string LINUX_PROMPT = "nettiller@linux01:~$ ";

	// The style of a descriptor is validated when it is set, so a value that is no style can only be put there from outside the constructor: the backing field of the member.
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Login>k__BackingField")]
	private static extern ref TransportLoginStyle LoginField(TransportDescriptor descriptor);

	private static TransportDescriptor TransportAuthenticated() => TransportDescriptor.ForCustom("acme-link");

	private static TransportDescriptor Dialog() => TransportDescriptor.ForCustom("acme-dialog") with { Login = TransportLoginStyle.InBandDialog };

	private static DeviceConnectionOptions Options(string deviceType, TransportDescriptor transport) =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = deviceType,
			Username = "netops",
			Password = "login-p4ssword",
			Transport = transport,
		};

	/// <summary>
	/// Verifies that a platform that accepts the login of the transport opens a session over a protocol of a name that no platform lists, so that cisco_ios and linux are reached over a protocol a package adds.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="prompt">The prompt of the loopback device.</param>
	[Theory]
	[InlineData("cisco_ios", CISCO_PROMPT)]
	[InlineData("linux", LINUX_PROMPT)]
	public async Task CreateAsync_WithACustomProtocolThatAuthenticatesInTheTransport_IsAccepted(string deviceType, string prompt)
	{
		// Arrange
		LoopbackDevice device = new(prompt);
		IDeviceTransport transport = await OpenAsync(device);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(deviceType, TransportAuthenticated()), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.NotEmpty(device.Received);
	}

	/// <summary>
	/// Verifies that a platform that accepts a login dialog in the session opens a session over a protocol whose login is such a dialog, whatever the protocol is named.
	/// </summary>
	[Fact]
	public async Task CreateAsync_CiscoIosWithACustomProtocolWhoseLoginIsADialog_IsAccepted()
	{
		// Arrange
		LoopbackDevice device = new(CISCO_PROMPT);
		IDeviceTransport transport = await OpenAsync(device);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options("cisco_ios", Dialog()), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a platform that accepts only the login of the transport refuses a protocol whose login is a dialog with the fixed text, writes nothing to the transport and closes it.
	/// </summary>
	[Fact]
	public async Task CreateAsync_LinuxWithACustomProtocolWhoseLoginIsADialog_IsRefusedAndClosesTheTransport()
	{
		// Arrange
		LoopbackDevice device = new(LINUX_PROMPT);
		IDeviceTransport transport = await OpenAsync(device);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, Options("linux", Dialog()), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(NOT_SUPPORTED, failure.Message);
		Assert.Empty(device.Received);
		Assert.False(transport.IsAlive);
	}

	/// <summary>
	/// Verifies that a descriptor whose login style is no style (the unset value, or a number outside the enumeration, which only reflection can put there) is refused with the fixed text, and never logs in the way a transport
	/// that authenticates does: nothing is written to the transport, which is closed.
	/// </summary>
	/// <param name="style">The number that the login style of the descriptor holds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	[InlineData(99)]
	public async Task CreateAsync_WithALoginStyleThatIsNoStyle_IsRefusedAndDoesNotLogInThroughTheTransport(int style)
	{
		// Arrange
		LoopbackDevice device = new(CISCO_PROMPT);
		IDeviceTransport transport = await OpenAsync(device);
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();
		LoginField(descriptor) = (TransportLoginStyle)style;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => DeviceSession.CreateAsync(transport, Options("cisco_ios", descriptor), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(NOT_SUPPORTED, failure.Message);
		Assert.Empty(device.Received);
		Assert.False(transport.IsAlive);
	}
}
