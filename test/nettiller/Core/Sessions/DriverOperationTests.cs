// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the two things a vendor driver needs to prepare a session in its own order and to run an operation of its own under the rules of the session: the setup steps on their own, and a
/// driver-built operation or commit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverOperationTests
{
	private const string DEVICE_TYPE = "driver_operation";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private Task<DeviceSession> OpenAsync(ModalDevice device)
	{
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, static () => new SetupFirstDriver()).Build();
		return TestSessions.OpenAsync(device.Transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
	}

	/// <summary>
	/// Verifies that the setup steps run on their own: a driver that reads the first prompt and then runs the steps writes the Enter of the session and the commands of the steps, in order, and
	/// finds no base prompt, because nothing asked for one.
	/// </summary>
	[Fact]
	public async Task RunSetupAsync_WritesTheStepsInOrder_AndFindsNoBasePrompt()
	{
		// Arrange & Act
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await OpenAsync(device);

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n"], device.Transport.Writes);
		Assert.Equal(string.Empty, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that an operation a driver built runs with the context of the session: what it writes reaches the device, and the context is the one of the platform.
	/// </summary>
	[Fact]
	public async Task RunDriverAsync_RunsTheOperationWithTheContextOfTheSession()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await OpenAsync(device);
		int before = device.Transport.Writes.Count;

		// Act
		string platform = await session.RunDriverAsync(
			async (context, token) =>
			{
				await context.WriteLineAsync("show clock", token);
				return context.Descriptor.Name;
			},
			Token);

		// Assert
		Assert.Equal("cisco_ios", platform);
		Assert.Equal(["show clock\n"], device.Transport.Writes.Skip(before));
	}

	/// <summary>
	/// Verifies that an operation a driver built is refused once the session is closed, before it starts: the refusal is thrown by the call and is not carried by the task.
	/// </summary>
	[Fact]
	public async Task RunDriverAsync_AfterTheSessionClosed_ThrowsObjectDisposed()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		DeviceSession session = await OpenAsync(device);
		await session.DisposeAsync();

		// Act & Assert
		Assert.Throws<ObjectDisposedException>(() => { _ = session.RunDriverAsync((_, _) => ValueTask.FromResult(0), Token); });
	}

	/// <summary>
	/// Verifies that a commit a driver built and the device refused leaves the shell state known: the refusal is judged from a complete reply.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_WhenTheDeviceRefusesTheCommit_KeepsTheShellStateKnown()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceConfigException refusal = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.CommitWithAsync((_, _) => throw new DeviceConfigException("The commit failed; the device did not report success."), comment: null, detail: null, Token));

		// Assert
		Assert.Equal("The commit failed; the device did not report success.", refusal.Message);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a commit a driver built and whose read failed is not shell-safe: the session cannot vouch for the shell, so it is poisoned.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_WhenTheReadFails_PoisonsTheSession()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.CommitWithAsync((_, _) => throw new DeviceReadTimeoutException("The read timed out."), comment: null, detail: null, Token));

		// Assert
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the output of a commit a driver built is the output of the commit.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_ReturnsTheOutputOfTheCommit()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string output = await session.CommitWithAsync(static (_, _) => ValueTask.FromResult("commit complete"), comment: null, detail: null, Token);

		// Assert
		Assert.Equal("commit complete", output);
	}

	// A driver that reads the first prompt and runs the setup steps, as a platform that finds its base prompt late does.
	private sealed class SetupFirstDriver() : DeviceDriver(VendorDescriptors.CiscoIos())
	{
		protected internal override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
		{
			_ = await context.ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken);
			await DescriptorFlows.RunSetupAsync(context, cancellationToken);
		}
	}
}
