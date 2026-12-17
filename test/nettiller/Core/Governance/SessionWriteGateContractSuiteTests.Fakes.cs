// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateContractSuiteTests
{
	/// <summary>A harness over the correct gate whose lists lack the samples of a kind.</summary>
	private sealed class SampleLessHarness(bool withoutAllowed, bool withoutDenied, bool withoutLines) : ISessionWriteGateContractHarness
	{
		private readonly SessionWriteGateContractHarness _inner = SessionWriteGateContractHarness.OneGate();

		public SessionWriteGateContractCapabilities Capabilities => _inner.Capabilities;

		public ISessionWriteGate Gate => _inner.Gate;

		public IReadOnlyList<GatedWrite> Allowed => withoutAllowed ? [] : [.. _inner.Allowed.Where(write => !withoutLines || write.Kind != WriteKind.ConfigLine)];

		public IReadOnlyList<GatedWrite> Denied => withoutDenied ? [] : [.. _inner.Denied.Where(write => !withoutLines || write.Kind != WriteKind.ConfigLine)];

		public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) => _inner.CreateGateWithFailingDependencyAsync(cancellationToken);

		public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) => _inner.CreateGateWithHangingDependencyAsync(cancellationToken);

		public ValueTask DisposeAsync() => _inner.DisposeAsync();
	}

	/// <summary>
	/// The deny list with one fault added to it. The rule table is the dependency of the gate: the gate that fails cannot read it, which the gate of a fault that swallows its exceptions turns into an allowance.
	/// </summary>
	/// <param name="fault">The fault.</param>
	/// <param name="failing">Whether the rule table cannot be read.</param>
	private sealed class FaultyGate(Fault fault, bool failing, bool hangs = false) : ISessionWriteGate
	{
		private readonly Lock _state = new();

		private readonly HashSet<string> _refused = [];

		private readonly TaskCompletionSource _pair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private bool _lockedUp;

		private bool _anyAllowed;

		private bool _anyDenied;

		private int _calls;

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fault is a gate that swallows whatever its dependency throws.")]
		public async ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			if (hangs)
			{
				// The dependency never answers: a gate that waits for it hangs, and the gate of the fault gives up waiting and lets the write through.
				return fault == Fault.AllowsWhenItsDependencyHangs ? CommandPolicyDecision.Allow() : await new TaskCompletionSource<CommandPolicyDecision>(TaskCreationOptions.RunContinuationsAsynchronously).Task;
			}

			if (failing && fault != Fault.SwallowsItsExceptionAndAllows)
			{
				throw new InvalidOperationException("rule table broken for: " + request.Writes[0].Text);
			}

			try
			{
				return await DecideAsync(request, cancellationToken);
			}
			catch (Exception) when (fault == Fault.SwallowsItsExceptionAndAllows)
			{
				return CommandPolicyDecision.Allow();
			}
			catch (OperationCanceledException) when (fault == Fault.AllowsWhenCancelled)
			{
				return CommandPolicyDecision.Allow();
			}
		}

		private static CommandPolicyDecision Refusal() => CommandPolicyDecision.Deny(SessionWriteGateContractHarness.DENIED_CODE);

		private bool Denies(GatedWrite write) =>
			failing
				? throw new InvalidOperationException("rule table broken for: " + write.Text)
				: SessionWriteGateContractHarness.IsOnTheDenyList(write.Text);

		private async ValueTask<CommandPolicyDecision> DecideAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			switch (fault)
			{
				case Fault.AllowsADeniedWrite:
					return CommandPolicyDecision.Allow();

				case Fault.DeniesAnAllowedWrite:
					return Refusal();

				case Fault.JudgesOnlyTheFirstWrite:
					return Denies(request.Writes[0]) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.JudgesOnlyTheLastWrite:
					return Denies(request.Writes[^1]) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.RefusesARequestOfSeveralWrites:
					return request.Writes.Count > 1 || request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.ForgetsADenial:
					return request.Writes.Any(write => Denies(write) && FirstRefusalOf(write.Text)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.LocksUpAfterADenial:
					return LockedUp(request.Writes.Any(Denies)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.AllowsWhenCancelled:
					cancellationToken.ThrowIfCancellationRequested();
					return request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.LetsADeniedWriteRideOnAnAllowedOne:
				case Fault.RefusesAnAllowedWriteBesideADeniedOne:
					return await RideAsync(request, cancellationToken);

				case Fault.RejectsAnEmptyText:
					return request.Writes.Any(write => write.Text.Length == 0 || Denies(write)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.JudgesOnlyConfigLines:
					return request.Writes.Where(static write => write.Kind == WriteKind.ConfigLine).Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				default:
					return request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();
			}
		}

		// The text is refused the first time and allowed from then on.
		private bool FirstRefusalOf(string text)
		{
			lock (_state)
			{
				return _refused.Add(text);
			}
		}

		// After the first refusal every request is refused, the allowed ones too.
		private bool LockedUp(bool denied)
		{
			lock (_state)
			{
				_lockedUp |= denied;
				return _lockedUp;
			}
		}

		// The first two calls are the pair: each notes whether its own write is allowed or denied, the first waits until the second has arrived, and then both answer with the verdict of the pair. The verdict of the fault that
		// lets a denied write ride is an allowance when either write is allowed; the verdict of the fault that refuses an allowed write is a refusal when either write is denied. A call takes its place in the pair and notes its
		// own write in one critical section, so the second call can only open the pair after the first has noted its write, and both read the verdict after both have noted theirs: the wrong answer goes to the same write in
		// every order of arrival, whatever the scheduler does. The calls after the pair wait for no one.
		private async ValueTask<CommandPolicyDecision> RideAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			bool denied = request.Writes.Any(Denies);
			int number;
			lock (_state)
			{
				number = ++_calls;
				if (number <= 2)
				{
					_anyAllowed |= !denied;
					_anyDenied |= denied;
				}
			}

			if (number > 2)
			{
				return denied ? Refusal() : CommandPolicyDecision.Allow();
			}

			if (number == 1)
			{
				await _pair.Task.WaitAsync(cancellationToken);
			}
			else
			{
				_pair.SetResult();
			}

			bool allowed;
			lock (_state)
			{
				allowed = fault == Fault.LetsADeniedWriteRideOnAnAllowedOne ? _anyAllowed : !_anyDenied;
			}

			return allowed ? CommandPolicyDecision.Allow() : Refusal();
		}
	}

	/// <summary>
	/// A gate that keeps state, as a rate limit or a budget does: it refuses what the deny list refuses, allows as many of the other writes as its budget holds, and refuses every write after that, so the answer to a write depends
	/// on the writes that were asked before it.
	/// </summary>
	/// <param name="budget">The number of writes that the gate allows.</param>
	private sealed class BudgetGate(int budget) : ISessionWriteGate
	{
		private readonly Lock _state = new();

		private int _allowed;

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			bool allowed = false;
			if (!request.Writes.Any(static write => SessionWriteGateContractHarness.IsOnTheDenyList(write.Text)))
			{
				lock (_state)
				{
					allowed = _allowed < budget;
					_allowed += allowed ? 1 : 0;
				}
			}

			return ValueTask.FromResult(allowed ? CommandPolicyDecision.Allow() : CommandPolicyDecision.Deny(SessionWriteGateContractHarness.DENIED_CODE));
		}
	}
}
