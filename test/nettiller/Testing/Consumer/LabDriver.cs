// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// The driver of the platform that a consumer of the test-support package writes for its own lab: a platform that is data only, in the dialogue of the in-memory device (configure, a candidate that a commit puts in force, and a commit that is rolled back unless it is confirmed).
/// </summary>
/// <remarks>
/// The in-memory device speaks one fixed dialogue, so a consumer whose real platform speaks another describes the dialogue of the device here and keeps its own drivers for the replay of recordings. Nothing of this class is a type of the test-support package.
/// </remarks>
/// <param name="descriptor">The description of the platform.</param>
internal sealed class LabDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
{
	/// <summary>The device type of the lab platform: the name that a target gives to be served by this driver.</summary>
	internal const string DEVICE_TYPE = "lab_candidate";

	/// <summary>Describes the lab platform.</summary>
	/// <returns>A valid description whose commit can be confirmed within a number of minutes.</returns>
	internal static PlatformDescriptor Describe() => new()
	{
		Name = DEVICE_TYPE,
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(cfg\)\*?#[ \t]*\z" }],
		},
		Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit" },
		ErrorPatterns =
		[
			new ErrorPattern { Pattern = "^% Error", Options = RegexOptions.Multiline, Origin = PatternOrigin.Capture, Source = "the lab device" },
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			Command = "commit",
			SuccessPatterns = ["commit complete"],
			EmptyReplyIsSuccess = true,
			Features = CommitFeatures.Confirmed,
			ConfirmedTemplate = "commit confirmed {delay}",
			ConfirmUnit = ConfirmUnit.Minutes,
		},
	};
}
