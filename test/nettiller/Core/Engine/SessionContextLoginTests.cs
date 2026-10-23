// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of what a driver hook can ask the session about the way it logged in: the user name of the connection, and whether an enable secret exists.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionContextLoginTests
{
	private static SessionContext NewContext(ScriptedDeviceTransport transport, ManualTimeProvider time, string? username, string? enableSecret)
	{
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", time, username: username, secret: enableSecret);
		return new SessionContext(transport, options, VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, enableSecret), new PatternCache());
	}

	/// <summary>
	/// Verifies that the context reports the user name of the connection, so that a hook can answer a second login the device asks for.
	/// </summary>
	[Fact]
	public async Task Username_WithAUserName_ReportsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time, "netops", TestSessions.SECRET);

		// Act
		string? username = context.Username;

		// Assert
		Assert.Equal("netops", username);
	}

	/// <summary>
	/// Verifies that a connection without a user name, or with an empty one, reports none.
	/// </summary>
	/// <param name="username">The user name of the connection.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task Username_WithoutAUserName_ReportsNone(string? username)
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time, username, TestSessions.SECRET);

		// Act
		string? reported = context.Username;

		// Assert
		Assert.Null(reported);
	}

	/// <summary>
	/// Verifies that the context says whether an enable secret was configured, so that a platform asks before it types one.
	/// </summary>
	/// <param name="enableSecret">The enable secret of the connection.</param>
	/// <param name="expected">Whether the context reports a secret.</param>
	[Theory]
	[InlineData("s3cret", true)]
	[InlineData(null, false)]
	[InlineData("", false)]
	public async Task HasPrivilegedModeSecret_ReportsWhetherASecretWasConfigured(string? enableSecret, bool expected)
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time, "netops", enableSecret);

		// Act
		bool has = context.HasPrivilegedModeSecret;

		// Assert
		Assert.Equal(expected, has);
	}
}
