// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// End-to-end tests of the transcript sinks that <c>AddTranscriptSink</c> adds: through the container and the real client over a scripted device. They prove that a sink receives the session
/// scrubbed of the login password and the enable secret, that a keyed builder reaches its own domain and the default builder every domain, that the file sink of the session log directory and an added sink both receive, and
/// that in a composite a sink that throws, hangs, or whose store is gone does not change the result of the call or what the other sinks receive.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TranscriptSinkEndToEndTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string PASSWORD = "login-pass-47110815";

	// The password of the sudo of the scripted Linux shell, which the client types as the enable secret; it is short, so it is masked as a whole token.
	private const string SECRET = "s3cret";

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly TempDirectory _temp = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="TranscriptSinkEndToEndTests"/> class.</summary>
	public TranscriptSinkEndToEndTests()
	{
		_farm = new ScriptedDeviceFarm(_time)
		{
			ConfigureLinux = static shell =>
			{
				shell.Outputs["uname -r"] = ["6.8.0-generic"];
				shell.Outputs["echo it"] = [$"leak {PASSWORD} and {SECRET} end"];
			},
		};
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => new(HOST);

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_temp.Dispose();
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the test doubles.
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Action<NetTillerOptions> Domain(Action<NetTillerOptions>? more = null) => options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = PASSWORD;
		options.Port = 22;
		options.PrivilegedModeSecret = SECRET;
		more?.Invoke(options);
	};

	private static string AllText(ProbeTranscript transcript) => string.Concat(transcript.Entries.Select(static entry => entry.Text));

	private static async Task<CommandResult> RunAsync(INetTillerClient client, string command = "uname -r") => await client.SendCommandAsync(Target, command, cancellationToken: Ct);

	// The composite gives up on a sink that does not answer at 9 seconds, the recorder of the session at 10: advance the clock by the first when both timers exist, and once more only if the call is still not done.
	private async Task RunUntilDoneAsync(Task call)
	{
		for (int i = 0; i < 1000 && !call.IsCompleted; i++)
		{
			if (_time.LiveTimerCount >= 2)
			{
				_time.Advance(TimeSpan.FromSeconds(9));
			}

			await Task.Delay(10, Ct);
		}
	}

	/// <summary>
	/// Verifies that an added sink receives the transcript of a session of the client: one transcript for the call, the device type, what the device sent, and the close; and that it is the sink the session was given.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnAddedSink_GivesItTheTranscriptOfTheSession()
	{
		// Arrange
		ProbeTranscriptSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await RunAsync(client);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Same(sink, Assert.Single(_farm.Factory.Connections).TranscriptSink);
		ProbeTranscript transcript = Assert.Single(sink.Transcripts);
		Assert.Equal("linux", transcript.Session.DeviceType);
		Assert.Contains("6.8.0-generic", transcript.TextOf(TranscriptDirection.Read), StringComparison.Ordinal);
		Assert.Equal(TranscriptDirection.Close, transcript.Entries[^1].Direction);
		Assert.Equal(1, transcript.Disposals);
	}

	/// <summary>
	/// Verifies that the sink never sees the login password or the enable secret: a device that prints both has them masked in everything the sink receives.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnAddedSink_ScrubsThePasswordAndThePrivilegedModeSecret()
	{
		// Arrange
		ProbeTranscriptSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await RunAsync(client, "echo it");

		// Assert
		string text = AllText(Assert.Single(sink.Transcripts));
		Assert.Contains("leak ******** and ******** end", text, StringComparison.Ordinal);
		Assert.DoesNotContain(PASSWORD, text, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the domains: a sink the default builder added serves every domain, one a keyed builder added serves its own domain only, and the client of the keyed domain writes to both.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ReachesTheSinksOfTheDefaultBuilderAndOfTheOwnKeyOnly()
	{
		// Arrange
		SharedSink shared = new();
		LabSink labOnly = new();
		OtherSink otherOnly = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(shared));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(labOnly));
		_ = services.AddNetTiller(Domain(), "other").UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(otherOnly));
		ServiceProvider provider = Build(services);

		// Act
		_ = await RunAsync(provider.GetRequiredService<INetTillerClient>());
		int sharedAfterDefault = shared.Transcripts.Count;
		int labAfterDefault = labOnly.Transcripts.Count;
		_ = await RunAsync(provider.GetRequiredKeyedService<INetTillerClient>("lab"));

		// Assert
		Assert.Equal(1, sharedAfterDefault);
		Assert.Equal(0, labAfterDefault);
		Assert.Equal(2, shared.Transcripts.Count);
		_ = Assert.Single(labOnly.Transcripts);
		Assert.Empty(otherOnly.Transcripts);
	}

	/// <summary>
	/// Verifies that a sink added from the builder of each domain, with a new sink object each time, gives the keyed domain one transcript and not two.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASinkAddedFromEveryDomain_WritesOneTranscript()
	{
		// Arrange
		List<ProbeTranscriptSink> created = [];
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(AddNew(created)));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(AddNew(created)));
		INetTillerClient lab = Build(services).GetRequiredKeyedService<INetTillerClient>("lab");

		// Act
		_ = await RunAsync(lab);

		// Assert
		Assert.Equal(2, created.Count);
		Assert.Equal(1, created.Sum(static sink => sink.Transcripts.Count));
		Assert.IsType<ProbeTranscriptSink>(Assert.Single(_farm.Factory.Connections).TranscriptSink);
	}

	/// <summary>
	/// Verifies that with a session log directory and an added sink both receive the session: one NDJSON file is written and the added sink has the same read text.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASessionLogDirectoryAndAnAddedSink_WritesTheFileAndGivesTheSinkTheTranscript()
	{
		// Arrange
		GoodSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain(options => options.SessionLogDirectory = _temp.Path)).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await RunAsync(client, "echo it");

		// Assert
		string file = Assert.Single(Directory.GetFiles(_temp.Path));
		string written = await File.ReadAllTextAsync(file, Ct);
		Assert.Contains("leak ******** and ******** end", written, StringComparison.Ordinal);
		Assert.Contains("leak ******** and ******** end", AllText(Assert.Single(sink.Transcripts)), StringComparison.Ordinal);
		ISessionTranscriptSink[] members = [.. Assert.IsType<CompositeSessionTranscriptSink>(Assert.Single(_farm.Factory.Connections).TranscriptSink).Members];
		Assert.Same(sink, members[0]);
		Assert.IsType<FileSessionTranscriptSink>(members[1]);
	}

	/// <summary>
	/// Verifies that nothing changes for a client without an added sink: no sink without a directory, the file sink of the directory with one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutAnAddedSink_KeepsTodaysBehaviour()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain(options => options.SessionLogDirectory = _temp.Path), "files").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		_ = await RunAsync(provider.GetRequiredService<INetTillerClient>());
		_ = await RunAsync(provider.GetRequiredKeyedService<INetTillerClient>("files"));

		// Assert
		Assert.Null(_farm.Factory.Connections[0].TranscriptSink);
		Assert.IsType<FileSessionTranscriptSink>(_farm.Factory.Connections[1].TranscriptSink);
		_ = Assert.Single(Directory.GetFiles(_temp.Path));
	}

	/// <summary>
	/// Verifies that a sink that throws from every call does not change the result of the call or what the other sink receives: the call returns the output, and the other sink has the whole session, the close included.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenOneOfTwoSinksThrows_ReturnsTheResult_AndTheOtherKeepsTheWholeSession()
	{
		// Arrange
		BrokenSink broken = new() { AppendThrows = static _ => new IOException("disk /secret/path is full") };
		GoodSink good = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(broken).AddTranscriptSink(good));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await RunAsync(client);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		ProbeTranscript kept = Assert.Single(good.Transcripts);
		Assert.Contains("6.8.0-generic", kept.TextOf(TranscriptDirection.Read), StringComparison.Ordinal);
		Assert.Equal(TranscriptDirection.Close, kept.Entries[^1].Direction);
		Assert.Equal(1, kept.Disposals);
		Assert.Equal(1, Assert.Single(broken.Transcripts).Disposals);
	}

	/// <summary>
	/// Verifies that a sink that never answers does not hold the call, change its result, or keep the other sink from the whole session: the call ends when time reaches the cut of the composite.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenOneOfTwoSinksNeverAnswers_ReturnsTheResult_AndTheOtherKeepsTheWholeSession()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SlowSink slow = new() { AppendGate = never.Task };
		GoodSink good = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(slow).AddTranscriptSink(good));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		Task<CommandResult> call = RunAsync(client);
		await RunUntilDoneAsync(call);
		CommandResult result = await call.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		ProbeTranscript kept = Assert.Single(good.Transcripts);
		Assert.Contains("6.8.0-generic", kept.TextOf(TranscriptDirection.Read), StringComparison.Ordinal);
		Assert.Equal(TranscriptDirection.Close, kept.Entries[^1].Direction);
		never.SetResult();
	}

	/// <summary>
	/// Verifies that a session log directory that cannot be written does not change the result of the call when an added sink is also registered, and that the added sink keeps the whole session. (A directory alone still fails the
	/// call: the composite fails the session only when no sink is left.)
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDirectoryIsUnusableAndAnAddedSinkExists_ReturnsTheResult()
	{
		// Arrange
		string blocker = _temp.WriteFile("blocker", [1]);
		GoodSink good = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain(options => options.SessionLogDirectory = Path.Combine(blocker, "logs"))).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(good));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await RunAsync(client);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(TranscriptDirection.Close, Assert.Single(good.Transcripts).Entries[^1].Direction);
	}

	/// <summary>
	/// Verifies that a lone added sink that throws keeps the contract of a sink of a session: the call ends once with the fixed failure of the transcript, as it does for a sink given through the connection options.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheOnlySinkThrows_FailsWithTheFixedMessage()
	{
		// Arrange
		BrokenSink broken = new() { AppendThrows = static _ => new IOException("disk /secret/path is full") };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(broken));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => RunAsync(client));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that when every sink of a composite fails, the call fails once with the fixed failure, as it does for a single sink.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenEverySinkThrows_FailsWithTheFixedMessage()
	{
		// Arrange
		FirstSink first = new() { AppendThrows = static _ => new IOException("first") };
		SecondSink second = new() { AppendThrows = static _ => new IOException("second") };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(first).AddTranscriptSink(second));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => RunAsync(client));

		// Assert
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that every call opens a transcript of its own at every sink.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_CalledTwice_OpensOneTranscriptPerSessionAtEverySink()
	{
		// Arrange
		FirstSink first = new();
		SecondSink second = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(first).AddTranscriptSink(second));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await RunAsync(client);
		_ = await RunAsync(client);

		// Assert
		Assert.Equal(2, first.Transcripts.Count);
		Assert.Equal(2, second.Transcripts.Count);
		Assert.Equal(first.Transcripts[0].Session.SessionId, second.Transcripts[0].Session.SessionId);
		Assert.NotEqual(first.Transcripts[0].Session.SessionId, first.Transcripts[1].Session.SessionId);
	}

	private static ProbeTranscriptSink AddNew(List<ProbeTranscriptSink> created)
	{
		ProbeTranscriptSink sink = new();
		created.Add(sink);
		return sink;
	}

	// A domain keeps one sink of each type, so the sinks of one test are of types of their own.
	private sealed class SharedSink : ProbeTranscriptSink;

	private sealed class LabSink : ProbeTranscriptSink;

	private sealed class OtherSink : ProbeTranscriptSink;

	private sealed class BrokenSink : ProbeTranscriptSink;

	private sealed class GoodSink : ProbeTranscriptSink;

	private sealed class SlowSink : ProbeTranscriptSink;

	private sealed class FirstSink : ProbeTranscriptSink;

	private sealed class SecondSink : ProbeTranscriptSink;
}
