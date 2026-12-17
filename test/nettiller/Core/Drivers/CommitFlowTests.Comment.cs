// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

public sealed partial class CommitFlowTests
{
	#region The comment

	/// <summary>
	/// Verifies that the comment is placed in the template of the descriptor.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAComment_WritesTheTemplateWithTheComment()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithComment(), device, _time);

		// Act
		_ = await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a comment the commit line cannot carry is refused before anything is written, with the rule and without the comment in the message.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("run $(reboot)")]
	[InlineData("hello!")]
	public async Task CommitAsync_WithACommentThePlatformRefuses_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithComment(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", failure.ParamName);
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.DoesNotContain(comment, failure.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a comment is refused on a platform that has no commit comment.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithACommentOnAPlatformWithoutComments_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync("anything", Ct));

		// Assert
		Assert.Equal("comment", failure.ParamName);
		Assert.Equal(before, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that text in the comment that reads like a prompt or like the marker of a success neither ends the read of the reply nor makes a refused commit read as done, whether the connection
	/// verifies the echo or not.
	/// </summary>
	/// <param name="verifyEcho">Whether the connection verifies the echo.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithACommentThatReadsLikeAPromptAndAMarker_IsJudgedFromTheReplyAlone(bool verifyEcho)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "refused", CommitDelay = TimeSpan.FromSeconds(3) };
		PlatformDescriptor descriptor = WithComment("commit comment " + CommitSpec.COMMENT_TOKEN);
		await using DeviceSession session = verifyEcho
			? await CandidateDescriptors.OpenAsync(descriptor, device, _time)
			: await OpenWithoutEchoVerificationAsync(descriptor, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync("CHG #", Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Contains("refused", failure.Output, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment that reads like the success marker does not make a refused commit read as done.
	/// </summary>
	/// <param name="verifyEcho">Whether the connection verifies the echo.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithACommentThatReadsLikeTheSuccessMarker_DoesNotMakeARefusedCommitSucceed(bool verifyEcho)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "refused" };
		PlatformDescriptor descriptor = WithComment("commit comment " + CommitSpec.COMMENT_TOKEN) with
		{
			Commit = WithComment().Commit with { CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN, EmptyReplyIsSuccess = false },
		};
		await using DeviceSession session = verifyEcho
			? await CandidateDescriptors.OpenAsync(descriptor, device, _time)
			: await OpenWithoutEchoVerificationAsync(descriptor, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync("commit complete", Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	#endregion
}
