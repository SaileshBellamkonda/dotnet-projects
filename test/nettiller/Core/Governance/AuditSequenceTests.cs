// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="AuditEvent.Sequence"/>: one counter for the container, taken when an event is created, so that the numbers are unique and increase in the order in which the events were created, across concurrent
/// operations and across the credential domains that share a sink.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditSequenceTests : IDisposable
{
	private const string HOST = "audit-device.example.test";

	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceOperationContext ContextOf() => new(DeviceOperationKind.SendCommand, "device.example.com", 22, "linux", "device.example.com:22");

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static async Task RunAsync(AuditOperationFilter filter, Func<ValueTask<string>>? operation = null)
	{
		_ = await filter.InvokeAsync(ContextOf(), _ => operation is null ? ValueTask.FromResult("ok") : operation(), Ct);
	}

	/// <summary>
	/// Verifies that the events of one filter are numbered 1, 2, 3 in the order the operations ended, and that an event that a test creates by hand has no number.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sequence_OfOneFilter_CountsUpFromOne()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = new([sink], _time, _limit);

		// Act
		await RunAsync(filter);
		await RunAsync(filter);
		await RunAsync(filter);

		// Assert
		Assert.Equal([1L, 2L, 3L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.Equal(0L, new AuditEvent { Timestamp = _time.GetUtcNow(), Kind = DeviceOperationKind.SendCommand, Host = "h", Port = 22, DeviceType = "linux", Identity = "h:22", Outcome = AuditOutcome.Succeeded, Duration = TimeSpan.Zero }.Sequence);
	}

	/// <summary>
	/// Verifies that two filters over one counter, as the filters of two credential domains of a container are, never give the same number to two events, and that a number is greater than every number given before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sequence_OfTwoFiltersOverOneCounter_NeverRepeats()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditSequence sequence = new();
		AuditOperationFilter first = new([sink], _time, _limit, sequence: sequence);
		AuditOperationFilter second = new([sink], _time, _limit, sequence: sequence);

		// Act
		await RunAsync(first);
		await RunAsync(second);
		await RunAsync(first);
		await RunAsync(second);

		// Assert
		Assert.Equal([1L, 2L, 3L, 4L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
	}

	/// <summary>
	/// Verifies that the numbers are assigned when an event is created, which is when the operation ends: of two concurrent operations, the one that ends first has the lower number although it started last.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sequence_FollowsTheOrderInWhichTheOperationsEnd()
	{
		// Arrange
		RecordingAuditSink sink = new();
		AuditOperationFilter filter = new([sink], _time, _limit, sequence: new AuditSequence());
		TaskCompletionSource<string> release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task slow = RunAsync(filter, () => new ValueTask<string>(release.Task));

		// Act
		await RunAsync(filter);
		release.SetResult("late");
		await slow;

		// Assert
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
	}

	/// <summary>
	/// Verifies that the numbers of operations that run on many threads at once are the numbers 1 to N, each once: strictly increasing in the order they were taken, and none lost or repeated.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sequence_AcrossConcurrentOperations_IsUniqueAndGapFree()
	{
		// Arrange
		const int COUNT = 256;
		RecordingAuditSink sink = new();
		AuditSequence sequence = new();
		AuditOperationFilter[] filters = [new([sink], _time, _limit, sequence: sequence), new([sink], _time, _limit, sequence: sequence), new([sink], _time, _limit, sequence: sequence), new([sink], _time, _limit, sequence: sequence)];

		// Act
		await Task.WhenAll(Enumerable.Range(0, COUNT).Select(index => Task.Run(() => RunAsync(filters[index % filters.Length]), Ct)));

		// Assert
		long[] numbers = [.. sink.Events.Select(static auditEvent => auditEvent.Sequence).Order()];
		Assert.Equal([.. Enumerable.Range(1, COUNT).Select(static number => (long)number)], numbers);
	}

	/// <summary>
	/// Verifies that the audit of the credential domains of one container shares one counter: two clients, one sink, and no number twice.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sequence_OfTwoCredentialDomainsOfOneContainer_NeverRepeats()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ScriptedDeviceFarm farm = new(_time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(farm.Factory);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol();
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		DeviceTarget target = new(HOST);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal([null, "lab", null], sink.Events.Select(static auditEvent => auditEvent.CredentialDomain));
		Assert.Equal([1L, 2L, 3L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
	}

	private static Action<NetTillerOptions> Domain() => static options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "login-pass-47110815";
		options.Port = 22;
	};
}
