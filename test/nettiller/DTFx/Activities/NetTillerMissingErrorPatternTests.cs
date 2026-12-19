// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests of a configuration send to a platform that has no default error pattern (<c>linux</c>, <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c>): without a pattern of its own
/// and without <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/> the activity is refused before a line is sent, with a message that names the members of the request.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerMissingErrorPatternTests
{
	private static readonly string[] _lines = ["echo a", "echo b"];

	private static readonly string[] _rollback = ["rm a"];

	private static NetTillerConfigActivities Configs(FakeNetTillerClient client, string deviceType)
		=> TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = deviceType));

	/// <summary>
	/// Verifies that a request with no pattern and without the opt-out fails as unsupported before any line is sent and before any rollback could run, that the failure is not retriable and says
	/// nothing about a partial change, and that its message names both members of the request that fix it.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public async Task SendConfigV2Async_WithoutAPatternOnAPlatformWithoutADefault_IsUnsupportedBeforeAnyLine(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client, deviceType);

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }));

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.Contains("ErrorPattern", failure.Message, StringComparison.Ordinal);
		Assert.Contains("DeviceConfigOptions.NoDefaultErrorPattern", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("echo a", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsRollbackAttempted(failure));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that the explicit opt-out is sent to Core as an empty pattern, and that a pattern of the request is sent as it is: both are sent on such a platform.
	/// </summary>
	/// <param name="deviceType">A device type whose driver has no default error pattern.</param>
	/// <param name="optOut">Whether the request opts out; otherwise it names a pattern.</param>
	[Theory]
	[InlineData("linux", true)]
	[InlineData("generic", true)]
	[InlineData("generic_termserver", true)]
	[InlineData("terminal_server", true)]
	[InlineData("linux", false)]
	[InlineData("generic", false)]
	[InlineData("generic_termserver", false)]
	[InlineData("terminal_server", false)]
	public async Task SendConfigV2Async_WithTheOptOutOrAPatternOnAPlatformWithoutADefault_IsSent(string deviceType, bool optOut)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client, deviceType);
		DeviceConfigRequestV2 request = optOut
			? new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.NoDefaultErrorPattern }
			: new DeviceConfigRequestV2(_lines) { ErrorPattern = "command not found" };

		// Act
		DeviceConfigResultV2 result = await activities.SendConfigV2Async(request);

		// Assert
		Assert.True(result.Applied);
		ConfigOptions sent = Assert.Single(client.Configs).Options!;
		Assert.Equal(optOut ? string.Empty : "command not found", sent.ErrorPattern);
	}

	/// <summary>
	/// Verifies that a platform with a default pattern of its own is not refused when the request names none.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithoutAPatternOnAPlatformWithADefault_IsSent()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client, "cisco_ios");

		// Act
		DeviceConfigResultV2 result = await activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines));

		// Assert
		Assert.True(result.Applied);
		Assert.Null(Assert.Single(client.Configs).Options!.ErrorPattern);
	}
}
