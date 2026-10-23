// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// A harness for the session write gate contract over the gate that the container hands to a session: the gates are registered with <c>AddSessionWriteGate</c> on a container and composed as the container composes them (one
/// registered gate as it is, several as <c>CompositeSessionWriteGate</c>), so the contract runs against the real registration and composition, and not against a gate that was built by hand.
/// </summary>
/// <remarks>
/// <para>
/// The deny list of the gates is <see cref="DENIED_COMMAND"/>, <see cref="DENIED_LINE"/> and <see cref="DENIED_MODE_COMMAND"/>, judged on the text without the white space at its ends and whatever the kind of write: the samples are
/// the writes that the list denies and the writes that it does not, among them the configuration-mode command and the save that a configuration send carries. The reason code of a denial, <see cref="DENIED_CODE"/>, holds none of the texts.
/// </para>
/// <para>The harness is created for one scenario and disposed after it; it owns the containers that it built.</para>
/// </remarks>
internal sealed class SessionWriteGateContractHarness : ISessionWriteGateContractHarness
{
	/// <summary>The command that the deny list refuses.</summary>
	internal const string DENIED_COMMAND = "reload";

	/// <summary>The configuration line that the deny list refuses.</summary>
	internal const string DENIED_LINE = "no router bgp 65000";

	/// <summary>The configuration-mode command that the deny list refuses.</summary>
	internal const string DENIED_MODE_COMMAND = "configure exclusive";

	/// <summary>The reason code of a denial.</summary>
	internal const string DENIED_CODE = "gate.readonly";

	private readonly List<ServiceProvider> _providers = [];

	private readonly Func<ISessionWriteGate[]> _failingGates;

	private readonly Func<ISessionWriteGate[]>? _hangingGates;

	/// <summary>Initializes a new instance of the <see cref="SessionWriteGateContractHarness"/> class.</summary>
	/// <param name="gates">The gates to register, in registration order; every one must be of a type of its own, because the verb registers a type once.</param>
	/// <param name="failingGates">Creates the gates to register for the gate that fails.</param>
	/// <param name="capabilities">What the gate says about itself.</param>
	/// <param name="hangingGates">Creates the gates to register for the gate whose decision never comes, or <see langword="null"/> when the harness cannot make one hang.</param>
	internal SessionWriteGateContractHarness(ISessionWriteGate[] gates, Func<ISessionWriteGate[]> failingGates, SessionWriteGateContractCapabilities capabilities, Func<ISessionWriteGate[]>? hangingGates = null)
	{
		ArgumentNullException.ThrowIfNull(gates);
		ArgumentNullException.ThrowIfNull(failingGates);
		ArgumentNullException.ThrowIfNull(capabilities);

		_failingGates = failingGates;
		_hangingGates = hangingGates;
		Capabilities = capabilities;
		Gate = Compose(gates);
	}

	/// <summary>Gets the writes that the deny list allows: a command, two lines of configuration, a raw write, the configuration-mode command of a platform and a save.</summary>
	/// <value>The samples.</value>
	internal static IReadOnlyList<GatedWrite> AllowedWrites { get; } =
	[
		new() { Kind = WriteKind.Command, Text = "show clock" },
		new() { Kind = WriteKind.ConfigLine, Text = "hostname lab1" },
		new() { Kind = WriteKind.ConfigLine, Text = "description uplink" },
		new() { Kind = WriteKind.Raw, Text = "show version\n" },
		new() { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" },
		new() { Kind = WriteKind.Save, Text = string.Empty },
	];

	/// <summary>Gets the writes that the deny list denies: a command, a line of configuration, a raw write and a configuration-mode command.</summary>
	/// <value>The samples.</value>
	internal static IReadOnlyList<GatedWrite> DeniedWrites { get; } =
	[
		new() { Kind = WriteKind.Command, Text = DENIED_COMMAND },
		new() { Kind = WriteKind.ConfigLine, Text = DENIED_LINE },
		new() { Kind = WriteKind.Raw, Text = DENIED_COMMAND + "\n" },
		new() { Kind = WriteKind.ConfigModeCommand, Text = DENIED_MODE_COMMAND },
	];

	/// <inheritdoc/>
	public SessionWriteGateContractCapabilities Capabilities { get; }

	/// <inheritdoc/>
	public ISessionWriteGate Gate { get; }

	/// <inheritdoc/>
	public IReadOnlyList<GatedWrite> Allowed => AllowedWrites;

	/// <inheritdoc/>
	public IReadOnlyList<GatedWrite> Denied => DeniedWrites;

	/// <summary>Creates the harness of one registered gate, the deny list: the container hands it to the sessions as it is.</summary>
	/// <returns>The harness.</returns>
	internal static SessionWriteGateContractHarness OneGate() => new([new DenyListGate()], static () => [new FailingGate(GateFailure.Throws)], DefaultCapabilities(), static () => [new HangingGate()]);

	/// <summary>Creates the harness of two registered gates that split the deny list between them: the container composes them, all must allow, and the first denial wins.</summary>
	/// <returns>The harness.</returns>
	internal static SessionWriteGateContractHarness TwoGates() => new([new DenyListGate(), new SecondDenyListGate()], static () => [new DenyListGate(), new FailingGate(GateFailure.Throws)], DefaultCapabilities(), static () => [new DenyListGate(), new HangingGate()]);

	/// <summary>Creates the harness of two registered gates, the first of which allows everything and the second of which holds the whole deny list.</summary>
	/// <returns>The harness.</returns>
	internal static SessionWriteGateContractHarness AllowingGateFirst() => new([new AllowAllGate(), new DenyListGate()], static () => [new AllowAllGate(), new FailingGate(GateFailure.Throws)], DefaultCapabilities(), static () => [new AllowAllGate(), new HangingGate()]);

	/// <summary>Creates the harness of one registered gate that fails in one way when it is asked for its failing variant, and keeps the deny list otherwise.</summary>
	/// <param name="failure">How the failing gate fails.</param>
	/// <returns>The harness.</returns>
	internal static SessionWriteGateContractHarness FailingIn(GateFailure failure) => new([new DenyListGate()], () => [new FailingGate(failure)], DefaultCapabilities(), static () => [new HangingGate()]);

	/// <summary>The time bound that the harness says the composition puts on a call to a gate.</summary>
	internal static readonly TimeSpan CallBound = TimeSpan.FromSeconds(5);

	/// <summary>Gets what the gates of this harness say about themselves: they keep no state, the harness can make one fail or hang, and the composition has a time bound.</summary>
	/// <returns>The capabilities.</returns>
	internal static SessionWriteGateContractCapabilities DefaultCapabilities() => new() { DecidesPerWrite = true, CanFail = true, CallBound = CallBound };

	/// <inheritdoc/>
	public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Compose(_failingGates()));

	/// <inheritdoc/>
	public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) =>
		ValueTask.FromResult(Compose((_hangingGates ?? throw new NotSupportedException("The harness was made without a gate that hangs; it says so with no CallBound.")).Invoke()));

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_providers.Clear();
		return ValueTask.CompletedTask;
	}

	// Registers the gates with the verb of the governance builder and asks the container for the gate it hands to a session, as the client does when it creates a session.
	private ISessionWriteGate Compose(ISessionWriteGate[] gates)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance =>
		{
			foreach (ISessionWriteGate gate in gates)
			{
				_ = governance.AddSessionWriteGate(gate);
			}
		});
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return GovernanceServices.ComposeWriteGate(provider) ?? throw new InvalidOperationException("The container composed no gate for the gates that were registered.");
	}

	/// <summary>How a gate that fails does it.</summary>
	internal enum GateFailure
	{
		/// <summary>The call throws before it returns a task.</summary>
		Throws,

		/// <summary>The call returns a task that faults.</summary>
		Faults,

		/// <summary>The call answers nothing.</summary>
		AnswersNothing,

		/// <summary>The call cancels itself, although the caller did not.</summary>
		CancelsItself,

		/// <summary>The call denies with a reason code of its own.</summary>
		DeniesWithItsOwnCode,
	}

	/// <summary>The decision of the deny list about one text: refused when, without the white space at its ends, it is the command or the line that the list names.</summary>
	/// <param name="text">The text of a write.</param>
	/// <param name="denied">The texts that the gate refuses.</param>
	/// <returns><see langword="true"/> when the text is on the list.</returns>
	internal static bool IsDenied(string text, params ReadOnlySpan<string> denied) => denied.Contains(text.Trim(), StringComparer.Ordinal);

	/// <summary>The decision of the deny list of the first gate: refused when the text is the denied command, the denied line or the denied configuration-mode command.</summary>
	/// <param name="text">The text of a write.</param>
	/// <returns><see langword="true"/> when the text is on the list.</returns>
	internal static bool IsOnTheDenyList(string text) => IsDenied(text, DENIED_COMMAND, DENIED_LINE, DENIED_MODE_COMMAND);

	/// <summary>A gate with no rule: it allows every write.</summary>
	internal sealed class AllowAllGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	/// <summary>The deny list: it refuses a request when one of its writes is the denied command or the denied line, and keeps no state.</summary>
	internal sealed class DenyListGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			return ValueTask.FromResult(request.Writes.Any(static write => IsOnTheDenyList(write.Text)) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
		}
	}

	/// <summary>The second gate of a pair that splits the deny list: it refuses the denied line only.</summary>
	internal sealed class SecondDenyListGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			return ValueTask.FromResult(request.Writes.Any(static write => IsDenied(write.Text, DENIED_LINE)) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
		}
	}

	/// <summary>A gate whose decision never comes: it waits for a dependency that never answers, asynchronously (an unfinished task, never a blocked thread), and ignores its token.</summary>
	internal sealed class HangingGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			new(new TaskCompletionSource<CommandPolicyDecision>(TaskCreationOptions.RunContinuationsAsynchronously).Task);
	}

	/// <summary>A gate that cannot decide, in one of the ways a gate fails; what it throws quotes the text of the write, which the refusal must not.</summary>
	/// <param name="failure">How it fails.</param>
	internal sealed class FailingGate(GateFailure failure) : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			string quoted = "rule table broken for: " + request.Writes[0].Text;
			return failure switch
			{
				GateFailure.Throws => throw new InvalidOperationException(quoted),
				GateFailure.Faults => ValueTask.FromException<CommandPolicyDecision>(new InvalidOperationException(quoted)),
				GateFailure.AnswersNothing => ValueTask.FromResult<CommandPolicyDecision>(null!),
				GateFailure.CancelsItself => throw new OperationCanceledException(quoted),
				_ => ValueTask.FromResult(CommandPolicyDecision.Deny("gate.unavailable")),
			};
		}
	}
}
