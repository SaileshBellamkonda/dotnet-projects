// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Detection;

public sealed partial class SignatureDeviceTypeDetectorTests
{
	#region Letter case and noise

	/// <summary>
	/// Verifies that the fingerprints do not depend on letter case: the reply of each platform in lower case and in upper case identifies the same platform with the same accuracy.
	/// </summary>
	/// <param name="index">The position of the device.</param>
	/// <param name="platform">The platform, for the name of the row.</param>
	[Theory]
	[MemberData(nameof(SignatureDeviceIndexes))]
	public async Task Detect_WhenTheReplyIsInLowerOrUpperCase_ReportsTheSamePlatform(int index, string platform)
	{
		// Arrange
		DetectionDevice device = DetectionDevices.All[index];

		// Act
		(DeviceTypeDetectionResult lower, _) = await DetectAsync(device with { Replies = ChangeCase(device.Replies, upper: false) }, withBanner: false);
		(DeviceTypeDetectionResult upper, _) = await DetectAsync(device with { Replies = ChangeCase(device.Replies, upper: true) }, withBanner: false);

		// Assert
		Assert.Equal(platform, lower.BestMatch);
		Assert.Equal(platform, upper.BestMatch);
		Assert.Equal(device.ExpectedAccuracy, lower.BestAccuracy);
		Assert.Equal(device.ExpectedAccuracy, upper.BestAccuracy);
	}

	/// <summary>
	/// Verifies that terminal noise and a pager marker in the reply do not prevent a match.
	/// </summary>
	/// <param name="reply">The reply to <c>show version</c>.</param>
	[Theory]
	[InlineData("\u001b[1mCisco IOS Software\u001b[0m, C2960 Software")]
	[InlineData("Cisco IOS Software\r\n --More-- \r\nCopyright (c) 1986-2016 by Cisco Systems, Inc.")]
	[InlineData("\u001b[?25hCisco IOS Software")]
	public async Task Detect_WhenTheReplyCarriesEscapesOrAPagerMarker_StillReportsThePlatform(string reply)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", reply);

		// Assert
		Assert.Equal([new DeviceTypeMatch("cisco_ios", 90)], result.Candidates);
	}

	#endregion

	#region Scoring rules

	/// <summary>
	/// Verifies that a reply is scored only against the signatures of the command it answers: the text of IOS in the reply to any other probe identifies nothing.
	/// </summary>
	/// <param name="command">The command that gets the text.</param>
	[Theory]
	[InlineData("display version")]
	[InlineData("get system status")]
	[InlineData("show system info")]
	[InlineData("uname -a")]
	public async Task Detect_WhenTheTextOfAFingerprintAnswersAnotherCommand_ReportsNothing(string command)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync(command, "Cisco IOS Software");

		// Assert
		Assert.Empty(result.Candidates);
		Assert.Null(result.BestMatch);
	}

	/// <summary>
	/// Verifies that a reply that rejects the command is not scored, whatever fingerprint it quotes and in any letter case.
	/// </summary>
	/// <param name="phrase">The phrase of the rejection.</param>
	[Theory]
	[MemberData(nameof(RejectionPhrases))]
	public async Task Detect_WhenTheReplyRejectsTheCommandAndQuotesAFingerprint_ScoresNothing(string phrase)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", phrase + ": try a device that prints Cisco IOS Software");

		// Assert
		Assert.Empty(result.Candidates);
	}

	/// <summary>
	/// Verifies that texts that only look like a rejection do not stop the reply from being scored.
	/// </summary>
	/// <param name="phrase">The text.</param>
	[Theory]
	[MemberData(nameof(NonRejectionPhrases))]
	public async Task Detect_WhenTheReplyHoldsATextThatIsNoRejection_StillScoresIt(string phrase)
	{
		// Act
		DeviceTypeDetectionResult result = await DetectReplyAsync("show version", phrase + " Cisco IOS Software");

		// Assert
		Assert.Equal([new DeviceTypeMatch("cisco_ios", 90)], result.Candidates);
	}

	#endregion
}
