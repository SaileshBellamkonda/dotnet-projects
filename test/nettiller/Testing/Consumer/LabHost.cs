// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers;

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Builds the hosts of a consumer of the test-support package the way an application does: NetTiller is registered with the default drivers of the umbrella package and a driver of the consumer's own, the clock is a manual one, and the session protocol is chosen with the
/// builder verbs of the package.
/// </summary>
/// <remarks>
/// Everything here is public surface of NetTiller.Core, NetTiller.Drivers and NetTiller.Testing: a project that references those three packages and a test framework can write it as it stands.
/// </remarks>
internal static class LabHost
{
	/// <summary>The host that the targets of the consumer tests address.</summary>
	internal const string DEVICE_HOST = "lab1.example.test";

	/// <summary>The owner under which the consumer's own driver is added to the drivers scope.</summary>
	private const string OWNER = "Acme.Lab.Tests";

	/// <summary>Creates the target of a call to the lab device.</summary>
	/// <returns>A target that names the host of the lab and the device type of the consumer's own driver.</returns>
	internal static DeviceTarget Target() => new(DEVICE_HOST, DeviceType: LabDriver.DEVICE_TYPE);

	/// <summary>Registers NetTiller for the default credential domain: the default and the experimental drivers, the driver of the lab, the manual clock, and the options of a lab host.</summary>
	/// <param name="clock">The clock that becomes the <see cref="TimeProvider"/> of the container: a manual clock, or another one to see how the protocols refuse it.</param>
	/// <param name="sessionLogDirectory">The directory for the session logs and recordings, or <see langword="null"/> for none.</param>
	/// <param name="configure">Optional changes to the options of the host, applied after the directory is set.</param>
	/// <returns>The service collection and the builder of the default credential domain, so the caller chooses the protocol.</returns>
	internal static (ServiceCollection Services, INetTillerBuilder Builder) Register(TimeProvider clock, string? sessionLogDirectory = null, Action<NetTillerOptions>? configure = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(clock);
		INetTillerBuilder builder = services
			.AddNetTiller(options =>
			{
				options.SessionLogDirectory = sessionLogDirectory;
				configure?.Invoke(options);
			})
#pragma warning disable GBNP0001 // The lab host takes the experimental platforms, which no default verb adds.
			.ConfigureDrivers(static drivers => drivers
				.AddDefaultDrivers()
				.AddHuaweiDrivers()
#pragma warning restore GBNP0001
				.Add(OWNER, new DriverDefinition("Lab", LabDriver.Describe(), static platform => new LabDriver(platform))));
		return (services, builder);
	}

	/// <summary>Builds the container of a service collection with the checks of a host that validates its scopes.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider BuildProvider(IServiceCollection services) =>
		services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

	/// <summary>Creates the lines that the session of the consumer tests stages and commits.</summary>
	/// <returns>A new array of the two lines.</returns>
	internal static string[] SessionLines() => ["set a", "set b"];

	/// <summary>Runs the session of the consumer tests: one configuration call that stages the lines and commits them, which is one session on the device and so one recording.</summary>
	/// <param name="client">The client of the host.</param>
	/// <param name="lines">The lines to stage.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the call to complete.</param>
	/// <returns>The result of the configuration call.</returns>
	internal static Task<ConfigResult> RunSessionAsync(INetTillerClient client, IReadOnlyList<string> lines, CancellationToken cancellationToken) =>
		client.SendConfigAsync(Target(), lines, new ConfigOptions { CommitAfter = true }, cancellationToken);

	/// <summary>Records the session of the consumer tests: a host whose protocol is the fake device and whose transports are recorded runs the session on the manual clock.</summary>
	/// <param name="directory">The directory for the session logs and recordings of the host.</param>
	/// <param name="clock">The manual clock of the host.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the session to complete.</param>
	/// <param name="lines">The lines that the session stages, or <see langword="null"/> for the lines of <see cref="SessionLines"/>.</param>
	/// <param name="configure">Optional changes to the options of the host.</param>
	/// <returns>The result of the session and the files that the recording decorator wrote.</returns>
	internal static async Task<(ConfigResult Result, string[] Files)> RecordAsync(string directory, ManualTimeProvider clock, CancellationToken cancellationToken, IReadOnlyList<string>? lines = null, Action<NetTillerOptions>? configure = null)
	{
		(ServiceCollection services, INetTillerBuilder builder) = Register(clock, directory, configure);
		_ = builder.UseFakeDeviceProtocol().ConfigureDecorators(static decorators => decorators.AddRecording());
		await using ServiceProvider provider = BuildProvider(services);
		ConfigResult result = await RunSessionAsync(provider.GetRequiredService<INetTillerClient>(), lines ?? SessionLines(), cancellationToken);
		return (result, Directory.GetFiles(Path.Combine(directory, "recordings"), "*.ndjson"));
	}

	/// <summary>Replays a recording: a second host, whose protocol is the replay protocol, is given the recording for the host of the lab and runs a session on a manual clock of its own.</summary>
	/// <param name="recording">The recording of the host.</param>
	/// <param name="mode">How strictly the session has to repeat what the recording says it wrote.</param>
	/// <param name="clock">The manual clock of the replay host.</param>
	/// <param name="lines">The lines that the replayed session stages.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the session to complete.</param>
	/// <returns>The result of the replayed session.</returns>
	internal static async Task<ConfigResult> ReplayAsync(SessionRecording recording, ReplayMode mode, ManualTimeProvider clock, IReadOnlyList<string> lines, CancellationToken cancellationToken)
	{
		(ServiceCollection services, INetTillerBuilder builder) = Register(clock);
		_ = builder.UseReplayProtocol();
		await using ServiceProvider provider = BuildProvider(services);
		provider.GetRequiredService<ReplayRecordings>().Set(DEVICE_HOST, recording, mode);
		return await RunSessionAsync(provider.GetRequiredService<INetTillerClient>(), lines, cancellationToken);
	}
}
