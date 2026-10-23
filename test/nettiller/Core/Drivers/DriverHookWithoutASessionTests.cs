// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the save and commit flows run by a context that is no engine session, and of what a refused commit does when its candidate cannot be discarded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverHookWithoutASessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a save with a context of its own writes the save command and returns the reply: there is no session to watch for changes.
	/// </summary>
	[Fact]
	public async Task SaveAsync_WithAContextThatIsNoSession_WritesTheSaveCommand()
	{
		// Arrange
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Save = new SaveSpec { Command = "save", EmptyReplyIsSuccess = true } };
		FakeDriverContext context = new(descriptor, Echo("save"), new DriverReadResult { Text = "router#", Matched = new ReadPattern { Pattern = "#", Role = ReadPatternRole.Prompt } });

		// Act
		_ = await new DescriptorDriver(descriptor).SaveAsync(context, null, Ct);

		// Assert
		Assert.Contains("line:save", context.Actions);
	}

	/// <summary>
	/// Verifies that a commit with a context of its own writes the commit line and returns the reply of the device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAContextThatIsNoSession_WritesTheCommitLine()
	{
		// Arrange
		PlatformDescriptor descriptor = CandidateDescriptors.Base();
		FakeDriverContext context = new(descriptor with { Config = null }, Echo("commit"), Echo("commit complete\r\nrouter#"));

		// Act
		string output = await new DescriptorDriver(descriptor).CommitAsync(context, new CommitRequest(), Ct);

		// Assert
		Assert.Contains("line:commit", context.Actions);
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that after a refused commit a platform that reads the mode from its prompt discards where it is, without entering the configuration mode again.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenRefusedOnAPlatformThatTrustsItsPrompt_DiscardsWithoutEnteringAgain()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "% Error: commit failed" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(trustsPrompt: true), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		string[] written = [.. device.Transport.Writes.Skip(before).Where(static write => write != "\n")];
		Assert.Equal(1, written.Count(static write => write == "configure\n"));
		Assert.Equal("discard\n", written[Array.IndexOf(written, "commit\n") + 1]);
		Assert.Equal(1, device.Discards);
	}

	/// <summary>
	/// Verifies that a discard that fails after a refused commit does not replace the refusal that the caller has to see.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDiscardOfARefusedCommitFails_StillReportsTheRefusal()
	{
		// Arrange
		PlatformDescriptor descriptor = Persistent(trustsPrompt: true);
		FakeDriverContext context = new(
			descriptor with { Config = null },
			Echo("commit"),
			Echo("% Error: commit failed\r\nrouter#"),
			Echo("discard") with { Truncated = true });

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await new DescriptorDriver(descriptor).CommitAsync(context, new CommitRequest(), Ct));

		// Assert
		Assert.Contains("line:discard", context.Actions);
		Assert.Contains("commit failed", failure.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an enable question of a session that has no secret is left with the interrupt key, and that the failure is the authentication one.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithoutASecret_LeavesTheQuestion()
	{
		// Arrange
		ModalDevice device = new(_time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time, secret: null);

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Contains("\u0003", device.Transport.Writes);
		Assert.True(session.IsShellStateKnown);
	}

	private static DriverReadResult Echo(string line) => new() { Text = line + "\r\n" };

	private static PlatformDescriptor Persistent(bool trustsPrompt) =>
		CandidateDescriptors.Base() with
		{
			Prompt = CandidateDescriptors.Base().Prompt with { TrustsReplyPrompt = trustsPrompt },
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Persistent,
				Reject = RejectModel.KeepsAccepted,
				DiscardOnExit = false,
				DiscardCommand = "discard",
			},
		};
}
