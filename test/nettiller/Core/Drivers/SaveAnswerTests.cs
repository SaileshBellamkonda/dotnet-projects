// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the answer a caller gives to the question of a save: a response of its own, and the statement that the device is not going to ask.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SaveAnswerTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static string[] Written(CandidateDevice device, int after) => [.. device.Transport.Writes.Skip(after).Where(static write => write != "\n")];

	private static PlatformDescriptor Asking() => CandidateDescriptors.Base() with
	{
		Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, Confirm = true, ConfirmPattern = @"\[y/n\]", ConfirmResponse = "y", EmptyReplyIsSuccess = true },
	};

	/// <summary>
	/// Verifies that the response of the caller replaces the response of the descriptor.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithAResponse_TypesThatResponse()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveQuestion = "Overwrite? [y/n]" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Asking(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(confirmResponse: "Y", cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "save\n", "Y\n"], Written(device, before));
		Assert.Equal(["Y"], device.Answers);
	}

	/// <summary>
	/// Verifies that a caller who says the device does not ask gets a plain command: a prompt probe first, then the command, and no answer.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithoutConfirmation_ProbesThePromptThenSavesAndAnswersNothing()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Asking(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(confirm: false, cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "\n", "save\n"], [.. device.Transport.Writes.Skip(before)]);
		Assert.Empty(device.Answers);
		Assert.EndsWith("dev(cfg)#", output.TrimEnd(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the statement that the device asks changes nothing: the descriptor already knows the question.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithConfirmation_AnswersLikeTheDescriptor()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveQuestion = "Overwrite? [y/n]" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Asking(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(confirm: true, cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "save\n", "y\n"], Written(device, before));
	}

	/// <summary>
	/// Verifies that a response is ignored by a platform whose save asks nothing, so a caller that names one writes no extra line.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithAResponseOnAPlatformThatAsksNothing_WritesOnlyTheCommand()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(confirm: false, confirmResponse: "Y", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("Y\n", device.Transport.Writes.Skip(before));
		Assert.Empty(device.Answers);
	}
}
