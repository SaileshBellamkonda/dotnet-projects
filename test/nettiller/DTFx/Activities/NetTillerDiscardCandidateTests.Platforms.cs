// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The platforms that cannot discard their candidate configuration refuse the discard before a session is opened.
/// </summary>
public sealed partial class NetTillerDiscardCandidateTests
{
	/// <summary>
	/// Verifies that a device type that cannot discard its candidate is refused before a session is opened as well (the pre-flight of its driver runs
	/// with the flag): the private candidate of IOS-XR, VyOS, Huawei VRPv8, and Nokia SR Linux is discarded when configuration mode is left, and a platform without a commit model has none.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigV2Async_DiscardOnAPlatformThatCannotDiscard_IsRefusedBeforeASessionOpens(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client, deviceType);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError,
			ErrorPattern = PATTERN,
		})).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("cannot discard a candidate configuration", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}
}
