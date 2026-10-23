// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>: a driver whose cleanup undoes a change that outlives the session keeps that cleanup when the state of the shell is not known, and the
/// session does not abort the transport out from under it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSettingCleanupTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	private async Task<(DeviceSession Session, ControlledCloseTransport Transport, CleanupProbeDriver Driver)> OpenAsync(bool restores)
	{
		CleanupProbeDriver driver = new(restores);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("probe_os", () => driver).Build();
		ControlledCloseTransport transport = new(new ScriptedDeviceTransport(_time), CloseBehavior.Complete);
		DeviceSession session = await DeviceSession.CreateAsync(transport, TestSessions.Options("probe_os", _time, driverRegistry: registry), Ct);
		return (session, transport, driver);
	}

	/// <summary>
	/// Verifies that the base driver restores no setting of the device.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_ByDefault_IsFalse()
	{
		// Arrange
		DeviceDriver driver = new CleanupProbeDriver(restores: false);

		// Act & Assert
		Assert.False(driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that a session whose state is not known still runs the cleanup of a driver that restores a setting of the device, and skips the cleanup of any other driver.
	/// </summary>
	/// <param name="restores">Whether the driver restores a setting of the device.</param>
	/// <param name="expectedCleanups">How many times the cleanup ran.</param>
	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task DisposeAsync_WhenTheStateIsUnknown_RunsTheCleanupOnlyForADriverThatRestoresASetting(bool restores, int expectedCleanups)
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport, CleanupProbeDriver driver) = await OpenAsync(restores);
		session.NoteOperationFailure(new OperationCanceledException());

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(expectedCleanups, driver.CleanupCalls);
		Assert.Equal(expectedCleanups, transport.Inner.Writes.Count(static write => write == "restore\n"));
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that a session that gives up on an operation aborts the transport, except when the driver restores a setting of the device: the cleanup needs the connection, and the close is bounded.
	/// </summary>
	/// <param name="restores">Whether the driver restores a setting of the device.</param>
	/// <param name="expectedAborts">How many times the transport was aborted.</param>
	/// <param name="expectedCleanups">How many times the cleanup ran.</param>
	[Theory]
	[InlineData(true, 0, 1)]
	[InlineData(false, 1, 0)]
	public async Task SendCommandAsync_WhenCancelledMidCommand_AbortsTheTransportOnlyForADriverThatRestoresNothing(bool restores, int expectedAborts, int expectedCleanups)
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport, CleanupProbeDriver driver) = await OpenAsync(restores);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		_ = transport.Inner.OnRegex("^slow\n$", _ =>
		{
			cancellation.Cancel();
			return [];
		});

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("slow", cancellationToken: cancellation.Token));
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(expectedAborts, transport.AbortCalls);
		Assert.Equal(expectedCleanups, driver.CleanupCalls);
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that the cleanup of a session whose state is known runs as it always did, for either kind of driver.
	/// </summary>
	/// <param name="restores">Whether the driver restores a setting of the device.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DisposeAsync_WhenTheStateIsKnown_RunsTheCleanup(bool restores)
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport, CleanupProbeDriver driver) = await OpenAsync(restores);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.Equal(1, driver.CleanupCalls);
		Assert.Equal(0, transport.AbortCalls);
	}

	/// <summary>A driver on the generic platform that writes <c>restore</c> in its cleanup and says whether that restores a setting of the device.</summary>
	/// <param name="restores">Whether the cleanup restores a setting of the device.</param>
	private sealed class CleanupProbeDriver(bool restores) : DeviceDriver(GenericPlatform.Descriptor)
	{
		public int CleanupCalls { get; private set; }

		public override bool CleanupRestoresDeviceSettings => restores;

		protected internal override ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;

		protected internal override async ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
		{
			CleanupCalls++;
			await context.WriteLineAsync("restore", cancellationToken).ConfigureAwait(false);
		}
	}
}
