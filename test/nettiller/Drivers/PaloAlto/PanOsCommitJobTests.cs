// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of how a <c>paloalto_panos</c> commit job is judged: from its final result, with one marker of success that does not depend on letter case.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class PanOsCommitJobTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the marker of success is found in any letter case: the commit is applied when the final result says so, however the device cases it.
	/// </summary>
	/// <param name="spelling">How the device spells the result of the job.</param>
	[Theory]
	[InlineData("Configuration committed successfully")]
	[InlineData("configuration committed successfully")]
	[InlineData("CONFIGURATION COMMITTED SUCCESSFULLY")]
	public async Task CommitAsync_WhenTheFinalResultSaysSuccess_IsAppliedInAnyLetterCase(string spelling)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => inner?.Invoke(data)?.Select(chunk => chunk with { Text = chunk.Text.Replace("Configuration committed successfully", spelling, StringComparison.Ordinal) }).ToList();
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(spelling, output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that the progress of the job is not its result: a job that prints its progress and then fails is a failed commit, whatever the progress bar reached.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheJobReachesFullProgressAndThenFails_IsAFailedCommit()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Contains("100%", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("committed successfully", failure.Output, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that a commit whose validation fails, with the reply a PAN-OS 12.1.4 firewall printed (the rule name is made up), is a failed commit that carries the text of the device, and that the session leaves the
	/// configuration mode.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheValidationFails_CarriesTheTextOfTheDevice()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(
			"commit\n",
			"commit\r\nCommit job 7 is in progress. Use Ctrl+C to return to command prompt\r\n..........\r\nValidation Error:\r\n rulebase -> security -> rules -> bad-rule  is missing 'to'\r\n rulebase -> security -> rules is invalid\r\n[edit]\r\nadmin@PA-VM# ");
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Contains("Validation Error:", failure.Output, StringComparison.Ordinal);
		Assert.Contains("rulebase -> security -> rules -> bad-rule  is missing 'to'", failure.Output, StringComparison.Ordinal);
		Assert.Contains("rulebase -> security -> rules is invalid", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bad-rule", failure.Message, StringComparison.Ordinal);
		Assert.False(device.InConfig);
		Assert.Empty(device.Commits);
	}
}
