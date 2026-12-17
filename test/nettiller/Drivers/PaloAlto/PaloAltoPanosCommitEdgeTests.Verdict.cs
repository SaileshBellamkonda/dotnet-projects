// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

public sealed partial class PaloAltoPanosCommitEdgeTests
{
	#region Verdict of the job

	/// <summary>
	/// Verifies which results of the job count as success: the marker in any letter case, with more text after it, or inside a longer line counts; a different spelling, a double blank, a
	/// partial phrase, a failure text and an empty result do not. A job that does not succeed is a rejected configuration that carries the job text in its output.
	/// </summary>
	/// <param name="result">The lines the device prints after the progress.</param>
	/// <param name="succeeds">Whether the commit counts as a success.</param>
	[Theory]
	[MemberData(nameof(JobResults))]
	public async Task CommitAsync_WithAJobResult_CountsOnlyTheMarkerOfSuccess(string result, bool succeeds)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "..........55%", ".100%", result]);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(result, await commit, StringComparison.Ordinal);
		}
		else
		{
			DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
			Assert.Equal("commit", exception.Command);
			Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
			Assert.False(exception.IsRetriable);
			Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
			Assert.Contains("100%", exception.Output, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a job that succeeds without printing any progress is accepted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheJobSucceedsWithoutProgressLines_Succeeds()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [SUCCESS]);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(SUCCESS, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a job that fails before the progress reaches the end is a rejected configuration at once, with the job text in the output.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheJobFailsBeforeFullProgress_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "..........55%", "Commit failed", "Validation Error:"]);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.Contains("55%", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the echo of the commit line is not part of the verdict: a description that equals the marker, with a job that fails, is a failed commit.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDescriptionEqualsTheMarkerAndTheJobFails_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(SUCCESS, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that any occurrence of the marker after the echo counts: a progress line that contains it, followed by a job that fails, is judged a success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenAProgressLineContainsTheMarkerAndTheJobFails_Succeeds()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		JobReply(transport, "commit", [JOB_LINE, "note: " + SUCCESS + " is expected", ".100%", "Commit failed"]);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Commit failed", output, StringComparison.Ordinal);
	}

	#endregion
}
