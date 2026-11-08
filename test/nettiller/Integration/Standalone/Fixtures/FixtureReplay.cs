// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Replays the recording of a platform through the real driver of the platform and the real template engine: a host with the default drivers, the default templates and the replay protocol, on the manual clock, runs the scenario of the platform on the recording.
/// </summary>
/// <remarks>
/// The host registers every driver through <c>AddEveryDriver</c> and every template pack through <c>AddEveryTemplate</c>, never through the empty bundle of the engine, so the parse is the one a consumer of the packages gets. Nothing is opened over a network and
/// nothing sleeps: the replay transport advances the manual clock when the session waits for the recorded answer.
/// </remarks>
internal static class FixtureReplay
{
	/// <summary>The host name that the replayed session addresses; the recording is set for it.</summary>
	internal const string HOST = "recorded.example.test";

	/// <summary>Replays a recording.</summary>
	/// <param name="platform">The platform whose scenario is run.</param>
	/// <param name="recording">The recording to replay.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The results of the scenario on the replay.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> or <paramref name="recording"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">The recording cannot be replayed.</exception>
	/// <exception cref="ReplayMismatchException">The session wrote something that the recording does not expect.</exception>
	public static async Task<IReadOnlyList<RecordedResult>> RunAsync(RecordedPlatform platform, SessionRecording recording, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(recording);

		ManualTimeProvider clock = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(clock);
		_ = services
			.AddNetTillerWithDefaultDrivers(options =>
			{
				options.DeviceType = platform.DeviceType;

				// The timeouts of the live router hosts: the default read timeout (10 s) is shorter than a delay that a router can show, and a delay that the live run waited for must not time out on the replay.
				options.ConnectionTimeout = TimeSpan.FromSeconds(60);
				options.ReadTimeout = TimeSpan.FromSeconds(60);
				options.SessionCloseTimeout = TimeSpan.FromSeconds(20);
			})
			.UseTextExtractTemplates(static templates => templates.AddEveryTemplate())
			.UseReplayProtocol();
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			provider.GetRequiredService<ReplayRecordings>().Set(HOST, recording, ReplayMode.Tolerant);
			DeviceTarget target = new(HOST, DeviceType: platform.DeviceType);
			return await provider.GetRequiredService<INetTillerClient>()
				.ExecuteAsync(target, (session, token) => RecordedScenario.RunAsync(session, platform, token), cancellationToken)
				.ConfigureAwait(false);
		}
	}
}
