// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the opt-in time bound on a call to a session write gate or to a connection guard (<see cref="NetTillerOptions.GovernanceCallTimeout"/>): off, a hung call waits for the cancellation of the caller as it always did; on, a call that has not
/// answered at the bound is refused, fails closed with one fixed reason code, is audited and logged, and the session, the slot of the operation and the lease are released; an answer just before the bound is honoured, and the cancellation of the
/// caller still wins.
/// </summary>
/// <remarks>
/// <para>
/// Every test runs on a <see cref="ManualTimeProvider"/>: the double of the gate or the guard hangs asynchronously (an unfinished task, never a blocked thread) and says when it was asked, which is after the timer of the bound exists, so a test advances
/// the clock at that moment and never sleeps. The only real time is the fail-safe of <see cref="Settled{T}"/>, which turns a call that regressed into one that holds into a failure instead of a hang.
/// </para>
/// <para>
/// The class is split: this file holds the options and the gates, <c>GovernanceTimeBoundTests.Guard.cs</c> the guards and the bound of the outcome that a guard is told.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GovernanceTimeBoundTests
{
	private const string TIMED_OUT = "governance.timeout";

	private static readonly NetTillerOptionsValidator _validator = new();

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(5);

	// The real-time fail-safe of a test that waits for a call that a regression could hold: the call fails the test at this bound instead of hanging it.
	private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(10);
	private static readonly string[] _lines = ["hostname lab1", "interface GigabitEthernet0/1", "description uplink"];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static void Bounded(NetTillerOptions options) => options.GovernanceCallTimeout = _bound;

	private static void BoundedAndPooled(NetTillerOptions options)
	{
		Bounded(options);
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(60);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
		options.MaxConcurrentSessionsPerDevice = 2;
		options.DeviceType = "cisco_ios";
	}

	private static Task<T> Settled<T>(Task<T> task) => task.WaitAsync(_failSafe, TimeProvider.System, Ct);

	private static Task Settled(Task task) => task.WaitAsync(_failSafe, TimeProvider.System, Ct);

	private static AuditOperationFilter AuditOf(RecordingAuditSink sink, ManualTimeProvider time) => new([sink], time, TimeSpan.FromSeconds(10));

	private static ScriptedDeviceTransport NewIos(ManualTimeProvider time)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		return device.Attach(time);
	}

	private static FileTransferRequest Upload() => new() { Direction = FileTransferDirection.Put, RemotePath = "/tmp/archive.bin", Content = Encoding.ASCII.GetBytes("archive bytes") };

	private static WriteGateRequest RequestOf(string text) => new() { Writes = [new GatedWrite { Kind = WriteKind.Command, Text = text }], DeviceType = "linux" };

	/// <summary>
	/// A gate that hangs: for the first questions it returns a task that does not end until the test answers it, says when it was asked, and keeps the token it was given; after that it allows every request.
	/// </summary>
	/// <param name="hangsOn">Which requests hang; every request when <see langword="null"/>.</param>
	/// <param name="hangs">How many questions hang before the gate answers at once.</param>
	private sealed class HangingGate(Func<WriteGateRequest, bool>? hangsOn = null, int hangs = 1) : ISessionWriteGate
	{
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<CommandPolicyDecision> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _hanging;

		/// <summary>Gets a task that ends when the first question that hangs has been asked.</summary>
		public Task Asked => _asked.Task;

		/// <summary>Gets the token the gate was given for the question that hangs.</summary>
		public CancellationToken Token { get; private set; }

		/// <summary>Answers the question that hangs, as a gate that is slow would.</summary>
		/// <param name="decision">The decision.</param>
		public void Answer(CommandPolicyDecision decision) => _ = _answer.TrySetResult(decision);

		/// <summary>Fails the question that hangs, as a gate that fails late would.</summary>
		/// <param name="failure">The failure.</param>
		public void Fail(Exception failure) => _ = _answer.TrySetException(failure);

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			if ((hangsOn is not null && !hangsOn(request)) || Interlocked.Increment(ref _hanging) > hangs)
			{
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			}

			Token = cancellationToken;
			_ = _asked.TrySetResult();
			return new ValueTask<CommandPolicyDecision>(_answer.Task);
		}
	}

	#region Options

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	/// <summary>
	/// Verifies that the time bound is off by default and that a value from one millisecond up to int.MaxValue milliseconds is accepted.
	/// </summary>
	[Fact]
	public void Validate_WithTheBoundOffOrPositive_Succeeds()
	{
		// Act and Assert
		Assert.Null(new NetTillerOptions().GovernanceCallTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromMilliseconds(1)).Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromSeconds(30)).Succeeded);
		Assert.True(Validate(static options => options.GovernanceCallTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, oversized or sub-millisecond bound is refused and named in the failure, with the credential domain in front of it for a keyed one. A bound under one millisecond is refused because the timer of a
	/// call truncates it to zero milliseconds, so that every call to an asynchronous gate or guard would expire at once.
	/// </summary>
	/// <param name="ticks">The invalid bound in ticks (a tick is a hundred nanoseconds).</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-TimeSpan.TicksPerMillisecond)]
	[InlineData(-5000 * TimeSpan.TicksPerMillisecond)]
	[InlineData(1)]
	[InlineData(TimeSpan.TicksPerMillisecond / 2)]
	[InlineData(TimeSpan.TicksPerMillisecond - 1)]
	[InlineData(((long)int.MaxValue + 1) * TimeSpan.TicksPerMillisecond)]
	public void Validate_WithAZeroNegativeSubMillisecondOrOversizedBound_Fails(long ticks)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(options => options.GovernanceCallTimeout = TimeSpan.FromTicks(ticks));
		ValidateOptionsResult keyed = Validate(options => options.GovernanceCallTimeout = TimeSpan.FromTicks(ticks), "lab");

		// Assert
		Assert.StartsWith("GovernanceCallTimeout must be at least one millisecond and at most int.MaxValue milliseconds", Assert.Single(unkeyed.Failures!), StringComparison.Ordinal);
		Assert.StartsWith("[lab] GovernanceCallTimeout must be at least one millisecond and at most int.MaxValue milliseconds", Assert.Single(keyed.Failures!), StringComparison.Ordinal);
	}

	#endregion
}
