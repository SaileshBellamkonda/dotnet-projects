// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class PaloAltoPanosDriverTests
{
	#region Commit

	/// <summary>
	/// Verifies that committing from operational mode enters configuration mode, waits for the job to reach <c>100%</c>
	/// and for the success message, and leaves configuration mode.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromOperationalMode_RunsTheCommitJobAndLeavesConfigMode()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "commit\n", "\n", "exit\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Commit job 42 is in progress", output, StringComparison.Ordinal);
		Assert.Contains("100%", output, StringComparison.Ordinal);
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.False(device.InConfig);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(30));
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> becomes the quoted commit description.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedDescription()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit description \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that the driver waits for the success message even when it arrives well after the <c>100%</c> progress.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheSuccessMessageArrivesAfterTheProgressBar_StillSucceeds()
	{
		// Arrange
		PanosScript device = new() { MessageDelay = TimeSpan.FromSeconds(8) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that <c>100%</c> inside the description does not end the read at the command echo: the driver still waits
	/// for the job.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithProgressLikeTextInDescription_WaitsForTheJob()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync("coverage 100%", Ct);

		// Assert
		Assert.Equal(["commit description \"coverage 100%\""], device.Commits);
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(30));
	}

	/// <summary>
	/// Verifies that a failed commit leaves configuration mode and raises a configuration exception that carries the
	/// device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Contains("Validation Error", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Validation", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a description with a line break cannot inject a second command through the standard commit API.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLineBreakInComment_ThrowsArgumentException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nrevert config", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("revert", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("paloalto_panos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that PAN-OS has no save command, whatever arguments are supplied.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnPanos_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> plain = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> withCommand = session.SaveConfigAsync("save config", cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => plain);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withCommand);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		PanosScript device = new();
		device.ShowOutputs["show config running"] = ["<config version=\"10.1.0\">", "  <devices/>", "</config>"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("<config version=\"10.1.0\">\n  <devices/>\n</config>", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion
}
