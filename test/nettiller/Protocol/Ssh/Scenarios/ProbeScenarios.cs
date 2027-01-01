// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The server's own keep-alive probes: a command that prints nothing for longer than the probe window must still complete, because the client answers the probes.
/// </summary>
internal static class ProbeScenarios
{
	/// <summary>
	/// A command that is silent for nine seconds completes under a server that probes after two seconds of idleness and ends the session after two unanswered probes (OpenSSH
	/// <c>ClientAliveInterval 2</c>, <c>ClientAliveCountMax 2</c>: the session would be cut at six seconds). The probes are answered, so the session survives.
	/// </summary>
	/// <param name="transport">A transport on a server configured as above.</param>
	/// <param name="silentCommand">The command that prints nothing for the nine seconds and then prints <paramref name="doneMarker"/>.</param>
	/// <param name="doneMarker">The text printed at the end; it must not appear in the text of the command, which a terminal echoes.</param>
	/// <param name="cancellationToken">A token that abandons the scenario.</param>
	/// <returns>The time the command took.</returns>
	internal static async Task<TimeSpan> ServerProbe2x2_9sSilentCommandCompletesAsync(IDeviceTransport transport, string silentCommand, string doneMarker, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		await transport.WriteAsync(silentCommand + "\n", cancellationToken);

		string output = await SshHarness.ReadUntilAsync(transport, doneMarker, TimeSpan.FromSeconds(40), cancellationToken);
		watch.Stop();

		Assert.Contains(doneMarker, output, StringComparison.Ordinal);
		Assert.True(transport.IsAlive, "The session did not survive the silent command.");
		Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(8.5), $"The command finished after {watch.Elapsed.TotalSeconds:0.0} s: the silence did not last long enough to prove anything.");
		return watch.Elapsed;
	}

	/// <summary>
	/// The negative control: when the probes are not answered, the server cuts the session during the silence, which shows that the scenario above is decided by the answers and not by the server
	/// being lenient.
	/// </summary>
	internal static async Task<TimeSpan> UnansweredProbesCutTheSessionAsync(IDeviceTransport transport, string silentCommand, string doneMarker, Action sent, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		await transport.WriteAsync(silentCommand + "\n", cancellationToken);
		// The write returns once the text is queued, so it gets a moment to reach the wire before the caller cuts the client off.
		await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
		sent();

		_ = await Assert.ThrowsAsync<TimeoutException>(async () => await SshHarness.ReadUntilAsync(transport, doneMarker, TimeSpan.FromSeconds(40), cancellationToken));
		watch.Stop();

		Assert.False(transport.IsAlive);
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(9), $"The session was cut after {watch.Elapsed.TotalSeconds:0.0} s, after the command would have finished.");
		return watch.Elapsed;
	}
}
