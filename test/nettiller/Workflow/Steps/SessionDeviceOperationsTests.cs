// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for the parts of <see cref="SessionDeviceOperations"/> that do not need a live <see cref="DeviceSession"/>.
/// </summary>
/// <remarks>
/// The session-backed runner itself is thin glue over <see cref="INetTillerClient.ExecuteAsync{T}"/> and
/// <see cref="DeviceSession"/>, which cannot be created without a device; its end-to-end behavior belongs to the Core
/// transcript suite and to integration tests. What a write gate does to the commands and lines it sends, over a scripted
/// device, is in <see cref="SessionDeviceRunnerGovernanceTests"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionDeviceOperationsTests
{
	#region Constructors

	/// <summary>
	/// Verifies the argument guards of the session-backed types.
	/// </summary>
	[Fact]
	public void SessionBackedTypes_RejectNullArguments()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new SessionDeviceOperations(null!));
		Assert.Throws<ArgumentNullException>(() => new SessionDeviceRunner(null!));
	}

	/// <summary>
	/// Verifies that the runner rejects a null target or operation before touching the client.
	/// </summary>
	[Fact]
	public async Task SessionDeviceRunner_RejectsNullArguments()
	{
		// Arrange
		SessionDeviceRunner runner = new(new FakeNetTillerClient());

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => { _ = runner.RunAsync<int>(null!, (_, _) => Task.FromResult(1), CancellationToken.None); });
		Assert.Throws<ArgumentNullException>(() => { _ = runner.RunAsync<int>(new DeviceTarget("h"), null!, CancellationToken.None); });
		await Assert.ThrowsAsync<NotSupportedException>(() => runner.RunAsync(new DeviceTarget("h"), (_, _) => Task.FromResult(1), CancellationToken.None)).ConfigureAwait(true);
	}

	#endregion
}
