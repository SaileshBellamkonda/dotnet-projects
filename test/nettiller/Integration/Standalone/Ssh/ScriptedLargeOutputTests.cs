// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: a command with a very large output (a device configuration, <c>show tech-support</c>) over real SSH. An answer larger than one SSH data packet reaches the client in several of them, which the transport has to put together.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedLargeOutputTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>
	/// Verifies that an output of tens to hundreds of kilobytes arrives complete and in order, and that the server saw no failure.
	/// </summary>
	/// <param name="lines">The number of output lines (about 70 characters each).</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData(200)]
	[InlineData(800)]
	[InlineData(8000)]
	public async Task SendCommandAsync_WithALargeOutput_ArrivesCompleteAndInOrder(int lines)
	{
		// Arrange
		string[] output = [.. Enumerable.Range(0, lines).Select(static index => $"line {index:D5} of a very long device output with some padding to make it bigger")];
		await using ScriptedRig rig = await ScriptedRig.StartAsync("linux", customizeDevice: device => device.Outputs["show version"] = output, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, "show version", cancellationToken: limit.Token);

		// Assert
		string[] received = result.Output.Split('\n');
		Assert.Equal(lines, received.Length);
		Assert.Equal(output[0], received[0]);
		Assert.Equal(output[lines / 2], received[lines / 2]);
		Assert.Equal(output[^1], received[^1]);
		Assert.Empty(rig.Server.Errors);
	}
}
