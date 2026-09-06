// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The gate that the container hands to the sessions when more than one <see cref="ISessionWriteGate"/> is registered: it asks them in registration order, all must allow, and the first denial wins.
/// </summary>
/// <remarks>
/// <para>
/// Each gate is asked through <see cref="SessionWriteGates.AskAsync(ISessionWriteGate, WriteGateRequest, CallBound?, CancellationToken)"/>, so a gate that throws or answers nothing denies with <c>gate.failed</c> and the gates after it are not asked. The decision of the gate that allowed last
/// is not passed on; an allowed request answers with the default allowance. Created by <see cref="GovernanceServices.ComposeWriteGate"/>, which gives one registered gate to the sessions as it is.
/// </para>
/// <para>
/// A composition can carry the time bound of its credential domain (<see cref="NetTillerOptions.GovernanceCallTimeout"/>), which the client puts on it (<see cref="SessionWriteGates.Bound"/>): each gate then has the whole bound, one after the other,
/// and a gate that has not answered at the bound denies with the reason code of the bound, so the first denial wins as for any other.
/// </para>
/// </remarks>
internal sealed class CompositeSessionWriteGate : ISessionWriteGate
{
	private readonly ISessionWriteGate[] _gates;

	private readonly CallBound? _bound;

	/// <summary>Initializes a new instance of the <see cref="CompositeSessionWriteGate"/> class.</summary>
	/// <param name="gates">The gates, in registration order.</param>
	/// <param name="bound">The time bound on each question to a gate, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="gates"/> is <see langword="null"/>.</exception>
	internal CompositeSessionWriteGate(IEnumerable<ISessionWriteGate> gates, CallBound? bound = null)
	{
		ArgumentNullException.ThrowIfNull(gates);

		_gates = [.. gates];
		_bound = bound;
	}

	/// <summary>Makes the same composition with a time bound on each of its gates.</summary>
	/// <param name="bound">The time bound.</param>
	/// <returns>A composition of the same gates, in the same order, that gives each gate the whole <paramref name="bound"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="bound"/> is <see langword="null"/>.</exception>
	internal CompositeSessionWriteGate WithBound(CallBound bound)
	{
		ArgumentNullException.ThrowIfNull(bound);

		return new CompositeSessionWriteGate(_gates, bound);
	}

	/// <inheritdoc/>
	public async ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		foreach (ISessionWriteGate gate in _gates)
		{
			CommandPolicyDecision decision = await SessionWriteGates.AskAsync(gate, request, _bound, cancellationToken).ConfigureAwait(false);
			if (!decision.Allowed)
			{
				return decision;
			}
		}

		return CommandPolicyDecision.Allow();
	}
}
