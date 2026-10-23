// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the IOS XR description that need the internals of the core: the mode check of the session, which must get the prompt shapes right when a stale or a late configuration prompt is buffered, and the commit line that the engine makes from a commit request.
/// </summary>
/// <remarks>
/// The tests of the description that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrPlatformTests
{
	private const string PROMPT = "RP/0/RP0/CPU0:router";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a configuration prompt that is still buffered from an earlier command cannot answer the mode check, because the buffer is cleared before the Enter key is written.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenAStaleConfigurationPromptIsBuffered_AnswersFromTheNewPrompt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.Emit("\r\n" + PROMPT + "(config)#");
		transport.On("\n", [new ScriptChunk("\r\n" + PROMPT + "#", TimeSpan.FromMilliseconds(400))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a prompt repainted a moment after the answer is part of it, so the last prompt wins.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenTheLastPromptArrivesAfterAShortGap_UsesTheLastOne()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("\n", [new ScriptChunk("\r\n" + PROMPT + "(config)#"), new ScriptChunk("\r\n" + PROMPT + "#", TimeSpan.FromMilliseconds(150))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that the plan the engine builds from the description for the request of a comment or a trial commit is the line, the variant and the questions below, which the tests of the Cisco package pin for the plan the driver builds from its own options
	/// with the same literals, so the options of the device and the description do not drift apart.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="seconds">The delay in seconds, or <see langword="null"/>.</param>
	/// <param name="expected">The commit line.</param>
	/// <param name="variant">The variant of the commit.</param>
	[Theory]
	[InlineData(null, null, "commit", CommitVariant.Plain)]
	[InlineData("Nightly change", null, "commit comment Nightly change", CommitVariant.Plain)]
	[InlineData(null, 60, "commit confirmed 60", CommitVariant.Confirmed)]
	public void PlanCommit_WithACommentOrADelay_IsTheLineOfTheDescription(string? comment, int? seconds, string expected, CommitVariant variant)
	{
		// Arrange
		PlatformDescriptor descriptor = AllDrivers.Registry.Resolve("cisco_xr").Platform;
		CommitRequest request = new() { Comment = comment, ConfirmDelay = seconds is { } delay ? TimeSpan.FromSeconds(delay) : null };

		// Act
		CommitPlan fromRequest = DescriptorFlows.PlanCommit(descriptor, request);

		// Assert
		Assert.Equal(expected, fromRequest.Line);
		Assert.Equal(variant, fromRequest.Variant);
		Assert.Equal(descriptor.Commit.SuccessPatterns, fromRequest.SuccessPatterns);
		Assert.True(fromRequest.EmptyReplyIsSuccess);
		Assert.Equal(["y", "n"], fromRequest.Questions.Select(static question => question.Answer));
		Assert.Equal([false, true], fromRequest.Questions.Select(static question => question.Aborts));
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, XrScript Device)> OpenAsync()
	{
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		return (session, transport, device);
	}
}
