// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A scripted message device in memory, for a package or a test that wants an endpoint without a protocol server. A request is answered by the first rule that matches it.
/// </summary>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class InMemoryEndpointDevice : LoopbackDeviceBase
{
	private readonly Lock _script = new();

	private readonly List<Rule> _rules = [];

	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="InMemoryEndpointDevice"/> class.</summary>
	/// <param name="timeProvider">The clock of the delays, or <see langword="null"/> for the system clock; a test passes a <see cref="ManualTimeProvider"/>.</param>
	public InMemoryEndpointDevice(TimeProvider? timeProvider = null)
	{
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Adds a rule that answers a request.</summary>
	/// <param name="matches">Which requests the rule answers.</param>
	/// <param name="reply">The answer.</param>
	/// <param name="delay">How long the answer takes on the clock of the device.</param>
	/// <returns>This device.</returns>
	public InMemoryEndpointDevice Reply(Func<string, bool> matches, string reply, TimeSpan delay = default)
	{
		ArgumentNullException.ThrowIfNull(reply);

		return Add(new Rule(matches, reply, null, delay));
	}

	/// <summary>Adds a rule that fails a request, after the device has counted it.</summary>
	/// <param name="matches">Which requests the rule fails.</param>
	/// <param name="fault">What is thrown.</param>
	/// <param name="delay">How long the failure takes on the clock of the device.</param>
	/// <returns>This device.</returns>
	public InMemoryEndpointDevice Fail(Func<string, bool> matches, Exception fault, TimeSpan delay = default)
	{
		ArgumentNullException.ThrowIfNull(fault);

		return Add(new Rule(matches, null, fault, delay));
	}

	/// <summary>Opens a connection.</summary>
	/// <returns>The connection.</returns>
	public InMemoryEndpointConnection Connect()
	{
		NoteConnection();
		return new InMemoryEndpointConnection(this);
	}

	/// <summary>Opens a connection as the connect step of an endpoint request.</summary>
	/// <param name="context">The context of the connect step.</param>
	/// <param name="cancellationToken">A token to cancel the connect.</param>
	/// <returns>The connection and what it reports.</returns>
	public ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.FromResult(new DeviceEndpointConnection(Connect(), new DeviceEndpointInfo { ServerIdentity = "in-memory" }));
	}

	internal async ValueTask<string> ExchangeAsync(string request, CancellationToken cancellationToken)
	{
		NoteRequest(request);
		Rule? rule;
		lock (_script)
		{
			rule = _rules.Find(candidate => candidate.Matches(request));
		}

		if (rule is null)
		{
			throw new InvalidOperationException("No rule of the in-memory endpoint device answers the request.");
		}

		if (rule.Delay > TimeSpan.Zero)
		{
			// A timer of the clock of the device, so that a test that advances the clock ends the delay.
			TaskCompletionSource elapsed = new(TaskCreationOptions.RunContinuationsAsynchronously);
			ITimer timer = _timeProvider.CreateTimer(static state => ((TaskCompletionSource)state!).TrySetResult(), elapsed, rule.Delay, Timeout.InfiniteTimeSpan);
			await using ConfiguredAsyncDisposable scope = timer.ConfigureAwait(false);
			await elapsed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		return rule.Fault is null ? rule.Reply! : throw rule.Fault;
	}

	private InMemoryEndpointDevice Add(Rule rule)
	{
		ArgumentNullException.ThrowIfNull(rule.Matches);

		lock (_script)
		{
			_rules.Add(rule);
		}

		return this;
	}

	private sealed record Rule(Func<string, bool> Matches, string? Reply, Exception? Fault, TimeSpan Delay);
}
