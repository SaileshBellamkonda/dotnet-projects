// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.GovernedChanges;

/// <summary>The driver of the command language of the in-memory device: a configuration mode and a candidate configuration that is committed.</summary>
/// <param name="descriptor">The description of the platform.</param>
internal sealed class LabDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
{
	/// <summary>The device type that the driver is registered under.</summary>
	internal const string DEVICE_TYPE = "lab_candidate";

	/// <summary>Describes the platform.</summary>
	/// <returns>The description.</returns>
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
		},
	};
}
