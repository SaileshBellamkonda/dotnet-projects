// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What an <see cref="INetTillerOperationFilter"/> may know about the operation it wraps: the kind, the resolved device, and a bag for its own state.
/// </summary>
/// <remarks>
/// <para>
/// The context is built in the member that was called, after the target and the options are resolved and the request is checked, so the device type, the host and the port are the ones the connection will use,
/// and the actor is the one that the call was made for. It carries no credential, no command text and no output; <see cref="CommandCount"/> says how many command lines a call carries without quoting them. <see cref="ToString"/> prints the kind and the device type only.
/// </para>
/// <para>
/// One instance is shared by every filter of one call. <see cref="Items"/> is for the filters to hand state to each other, and is not thread-safe: a call runs its filters one after the other.
/// </para>
/// </remarks>
public sealed class DeviceOperationContext
{
	private string? _denialReasonCode;

	private IReadOnlyList<string>? _approvalReasonCodes;

	private IReadOnlyList<string>? _approvedReasonCodes;

	private Func<CancellationToken, ValueTask>? _admission;

	/// <summary>Initializes a new instance of the <see cref="DeviceOperationContext"/> class.</summary>
	/// <param name="kind">The operation.</param>
	/// <param name="host">The resolved host of the device.</param>
	/// <param name="port">The resolved TCP port.</param>
	/// <param name="deviceType">The resolved device type.</param>
	/// <param name="identity">The identity of the device: the device key when the target has one, else <c>host:port</c>; the key of the lease.</param>
	/// <param name="deviceKey">The device key of the target, or <see langword="null"/>.</param>
	/// <param name="credentialDomain">The service key of the client, or <see langword="null"/> for the default credential domain.</param>
	/// <param name="transportName">The name of the session protocol of the credential domain that made the call, or <see langword="null"/> when it is not known.</param>
	/// <param name="commandCount">The number of command or configuration lines the call carries.</param>
	/// <param name="actor">The actor of the call, or <see langword="null"/> for an anonymous caller.</param>
	/// <exception cref="ArgumentException"><paramref name="host"/>, <paramref name="deviceType"/> or <paramref name="identity"/> is <see langword="null"/>, empty or whitespace.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined, <paramref name="port"/> is outside 1 to 65535, or <paramref name="commandCount"/> is negative.</exception>
	public DeviceOperationContext(
		DeviceOperationKind kind,
		string host,
		int port,
		string deviceType,
		string identity,
		string? deviceKey = null,
		string? credentialDomain = null,
		string? transportName = null,
		int commandCount = 0,
		OperationActor? actor = null)
	{
		if (!Enum.IsDefined(kind))
		{
			throw new ArgumentOutOfRangeException(nameof(kind), "The operation kind is not defined.");
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentException.ThrowIfNullOrWhiteSpace(identity);
		ArgumentOutOfRangeException.ThrowIfNegative(commandCount);

		Kind = kind;
		Host = host;
		Port = port;
		DeviceType = deviceType;
		Identity = identity;
		DeviceKey = deviceKey;
		CredentialDomain = credentialDomain;
		TransportName = transportName;
		CommandCount = commandCount;
		Actor = actor;
	}

	/// <summary>Gets the operation.</summary>
	/// <value>The client member that was called.</value>
	public DeviceOperationKind Kind { get; }

	/// <summary>Gets the resolved host of the device.</summary>
	/// <value>The host name or address the connection will use.</value>
	public string Host { get; }

	/// <summary>Gets the resolved TCP port.</summary>
	/// <value>A port from 1 to 65535.</value>
	public int Port { get; }

	/// <summary>Gets the resolved device type.</summary>
	/// <value>The registry key of the platform, for example <c>linux</c>.</value>
	public string DeviceType { get; }

	/// <summary>Gets the identity of the device.</summary>
	/// <value><see cref="DeviceKey"/> when the target has one, else <c>host:port</c>. It is the key under which the device's sessions are counted, so two targets with the same identity are one device.</value>
	/// <remarks>The identity names a device: do not use it as a metric tag.</remarks>
	public string Identity { get; }

	/// <summary>Gets the device key of the target.</summary>
	/// <value>The key the caller gave to <see cref="DeviceTarget.DeviceKey"/>, or <see langword="null"/>.</value>
	public string? DeviceKey { get; }

	/// <summary>Gets the credential domain of the client.</summary>
	/// <value>The service key the client was registered under, or <see langword="null"/> for the default domain.</value>
	public string? CredentialDomain { get; }

	/// <summary>Gets the key of the session protocol of the credential domain that made the call.</summary>
	/// <value>The <see cref="TransportDescriptor.Key"/> of the protocol, for example <c>ssh</c>, or <see langword="null"/> when the transport is not known.</value>
	public string? TransportName { get; }

	/// <summary>Gets the value of the protocol attribute of the telemetry that the session protocol of the credential domain declares.</summary>
	/// <value>The <see cref="TransportDescriptor.TelemetryName"/> of the descriptor of the domain, or
	/// <see langword="null"/> when the context was not built by the client; the telemetry then bounds
	/// <see cref="TransportName"/> instead: the key itself when it has the shape of a protocol key, otherwise
	/// <c>other</c>.</value>
	internal string? TelemetryName { get; init; }

	/// <summary>Gets the network transport under the protocol of an endpoint call, for the telemetry; TCP for every command-line call.</summary>
	internal EndpointNetworkTransport NetworkTransport { get; init; }

	/// <summary>Gets or sets the session identifier of the endpoint lease of the call, for the span; <see langword="null"/> while the call holds none and for a command-line call.</summary>
	internal Guid? EndpointSessionId { get; set; }

	/// <summary>Gets or sets what makes the masker of the secrets of an endpoint call, for the text of its failure; <see langword="null"/> for a command-line call.</summary>
	internal Func<SecretMasker>? FailureSecrets { get; set; }

	/// <summary>Gets or sets a value indicating whether the call opens a stream, whose start the audit records whatever its failure mode.</summary>
	internal bool IsStream { get; set; }

	/// <summary>Gets the number of command or configuration lines the call carries.</summary>
	/// <value>Zero for an operation that sends none (a probe, a configuration read, an <see cref="INetTillerClient.ExecuteAsync{T}"/> operation).</value>
	public int CommandCount { get; }

	/// <summary>Gets whether the caller asked for a dry run: no text of the caller is written to the device.</summary>
	/// <value>
	/// <see langword="true"/> when the client built the context for a call that was made with <see cref="CommandOptions.DryRun"/> or <see cref="ConfigOptions.DryRun"/>; <see langword="false"/> for every other call and for a context that the client did not build.
	/// The audit filter copies it to <see cref="AuditEvent.IsDryRun"/>.
	/// </value>
	public bool IsDryRun { get; init; }

	/// <summary>Gets the name of the typed operation.</summary>
	/// <value>A name of 1 to 64 lower-case ASCII letters, digits, dots or hyphens that a management protocol gives to the operation, or <see langword="null"/> for an operation that has none (every command-line operation). It is bounded by its grammar, so it cannot carry free text.</value>
	/// <exception cref="ArgumentException">The value being set is outside the grammar; the message does not repeat it.</exception>
	public string? OperationName
	{
		get;
		init => field = value is null ? null : OperationNames.Check(value);
	}

	/// <summary>Gets the kind of access that the operation needs.</summary>
	/// <value>The access that the operation declares; <see cref="DeviceOperationAccess.Unspecified"/> by default, which anything that decides on access treats as a write. The operations of the command line leave it unspecified, except a configuration read with a command that the caller chose (<see cref="ConfigRetrievalOptions.Command"/>), which is a <see cref="DeviceOperationAccess.Write"/>.</value>
	public DeviceOperationAccess Access { get; init; }

	/// <summary>Gets the key of the protocol that carries the operation.</summary>
	/// <value>A protocol key (1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter), or <see langword="null"/> when the call is not a typed operation of a protocol.</value>
	/// <exception cref="ArgumentException">The value being set is not a protocol key; the message does not repeat it.</exception>
	public string? Protocol
	{
		get;
		init => field = value is null ? null : ProtocolKeys.Require(value, nameof(Protocol));
	}

	/// <summary>Gets the actor of the call.</summary>
	/// <value>The actor that the client resolved once for the call, after the target was resolved and the request checked
	/// (the target, then the ambient scope, then the provider), or <see langword="null"/> when the caller is anonymous.
	/// Every policy, hook and filter of one call sees the same actor.</value>
	/// <remarks>The actor is asserted by the caller and not verified, and <see cref="ToString"/> does not print it.</remarks>
	public OperationActor? Actor { get; }

	/// <summary>Gets the reason code of the first refusal by governance in this call.</summary>
	/// <value>The reason code that a command policy, an approval hook or a session write gate refused the call with, or <see langword="null"/> while none has. The audit filter reads it after the call has ended and records the call as <see cref="AuditOutcome.Denied"/>.</value>
	/// <remarks>
	/// The note is the client's own state and not the <see cref="Items"/> bag, which a filter of a plugin can read, change and remove. It is set at most once, by the first refusal, and read after the call whatever the call came to: a
	/// step of the product that catches the refusal of one write and goes on still leaves it set, which an exception that escaped the call could not do.
	/// </remarks>
	internal string? DenialReasonCode => Volatile.Read(ref _denialReasonCode);

	/// <summary>Gets the reason codes under which command policies asked for the approval of this call.</summary>
	/// <value>The distinct codes of the policies that answered <see cref="CommandPolicyDecision.RequireApproval"/> for the
	/// call, in the order in which they asked, as a read-only list; empty while none has: the call needs no approval, or
	/// the policies have not judged it yet. The code of the first policy that asked is the first item.</value>
	/// <remarks>
	/// <para>
	/// A command policy judges the commands of a request next to the preflight of the client, before the approval hooks are asked, so a hook reads this member to learn that the request in front of it is one that policies want approved, and under which codes. A hook that approves
	/// the request confirms the codes it approved in its answer (<see cref="ApprovalDecision.Approve"/>): the call goes on only when every hook allows it and every hook confirms every code, and a hook that allows without confirming approves nothing, so a hook that allows everything
	/// cannot approve a request that a policy wants approved. A hook that wants the first code reads <c>ApprovalReasonCodes[0]</c> when the list has an item.
	/// The note is the client's own state and not the <see cref="Items"/> bag; it is set at most once, with the codes of the one check of the call, and a hook cannot change the list it reads.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> ApprovalReasonCodes => Volatile.Read(ref _approvalReasonCodes) ?? ReasonCodeList.Empty.Items;

	/// <summary>Gets the reason codes whose approval was given for this call.</summary>
	/// <value>The codes of <see cref="ApprovalReasonCodes"/> that every approval hook allowed and confirmed, as a read-only
	/// list; empty before the hooks have answered, for a call that no policy asked to have approved, and for a call that a
	/// hook refused or did not confirm. The session write gate sees it
	/// (<see cref="PolicyContext.ApprovedReasonCodes"/>).</value>
	internal IReadOnlyList<string> ApprovedReasonCodes => Volatile.Read(ref _approvedReasonCodes) ?? ReasonCodeList.Empty.Items;

	/// <summary>Gets the bag in which filters keep state for the duration of one call.</summary>
	/// <value>A dictionary, empty at the start of the call. Keys are compared by ordinal comparison.</value>
	public IDictionary<string, object?> Items => field ??= new Dictionary<string, object?>(StringComparer.Ordinal);

	/// <summary>Notes that governance refused this call; the first note is kept.</summary>
	/// <param name="reasonCode">The reason code of the refusal; it follows the grammar of <see cref="ReasonCodes"/>.</param>
	/// <exception cref="ArgumentException"><paramref name="reasonCode"/> is not a reason code.</exception>
	internal void NoteDenial(string reasonCode) => _ = Interlocked.CompareExchange(ref _denialReasonCode, ReasonCodes.Check(reasonCode), null);

	/// <summary>Notes the codes under which command policies asked for the approval of this call; the first note is kept.</summary>
	/// <param name="reasonCodes">The codes; each follows the grammar of <see cref="ReasonCodes"/>. A repeated code is noted once, and an empty list is no note.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCodes"/> or one of its codes is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code is not a reason code.</exception>
	internal void NoteApprovalRequired(IReadOnlyList<string> reasonCodes) => Note(ref _approvalReasonCodes, reasonCodes);

	/// <summary>Notes the codes whose approval was given for this call, which are the codes that every approval hook allowed and confirmed; the first note is kept, so an approval is never widened.</summary>
	/// <param name="reasonCodes">The codes; each follows the grammar of <see cref="ReasonCodes"/>. A repeated code is noted once, and an empty list is no note.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCodes"/> or one of its codes is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code is not a reason code.</exception>
	internal void NoteApproved(IReadOnlyList<string> reasonCodes) => Note(ref _approvedReasonCodes, reasonCodes);

	private static void Note(ref IReadOnlyList<string>? note, IReadOnlyList<string> reasonCodes)
	{
		IReadOnlyList<string> codes = ReasonCodeList.Of(reasonCodes).Items;
		if (codes.Count > 0)
		{
			_ = Interlocked.CompareExchange(ref note, codes, null);
		}
	}

	/// <summary>Sets the question that the call asks of the session write gate before anything else of it is asked, so that an approver is never asked about a call that the gate then refuses.</summary>
	/// <param name="admission">The question: it returns when the gate allowed the call, and throws the refusal, after it noted the reason code with <see cref="NoteDenial"/>, when it did not.</param>
	/// <exception cref="ArgumentNullException"><paramref name="admission"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The question is the client's own state, as <see cref="DenialReasonCode"/> is, and is set by the one call that asks the gate for the request as a whole instead of for the writes of a session: the upload of a file. It is run by
	/// <see cref="AdmitAsync"/>, by the approval filter when the client has one, before the first hook, and otherwise by the operation itself, and it stays set until the gate has allowed the call (see <see cref="AdmitAsync"/>).
	/// </remarks>
	internal void RequireAdmission(Func<CancellationToken, ValueTask> admission)
	{
		ArgumentNullException.ThrowIfNull(admission);

		Volatile.Write(ref _admission, admission);
	}

	/// <summary>Asks the question that <see cref="RequireAdmission"/> set, until the gate has allowed the call.</summary>
	/// <param name="cancellationToken">A token to observe while the question is asked.</param>
	/// <returns>A task that completes when the gate allowed the call, or at once when the call set no question or the gate has allowed it already.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate refused the call, threw, or answered nothing, as the question reports it; the call stays un-admitted.</exception>
	/// <exception cref="OperationCanceledException">The caller canceled while the question was asked; the call stays un-admitted.</exception>
	/// <remarks>
	/// <para>
	/// The call counts as admitted only after the gate allowed it. A refusal, a failure or a cancellation leaves the question in place, so a filter that runs the rest of the call again (a retry, or a timeout that cancels and retries) has the
	/// gate asked again and never finds the call let through by an earlier attempt that the gate refused. After an allowance the admission is complete for the rest of the call: the approval filter asks the question before the hooks, and
	/// the operation behind the filters finds it answered, so the gate is asked once on the way that nothing refuses, whatever the filters do afterwards.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal ValueTask AdmitAsync(CancellationToken cancellationToken)
	{
		Func<CancellationToken, ValueTask>? admission = Volatile.Read(ref _admission);
		return admission is null ? ValueTask.CompletedTask : AskAsync(admission, cancellationToken);
	}

	private async ValueTask AskAsync(Func<CancellationToken, ValueTask> admission, CancellationToken cancellationToken)
	{
		await admission(cancellationToken).ConfigureAwait(false);

		// The gate allowed the call: only now is it admitted, and only the question that was answered is cleared, never a newer one.
		_ = Interlocked.CompareExchange(ref _admission, null, admission);
	}

	/// <inheritdoc/>
	public override string ToString() => $"DeviceOperationContext {{ {Kind}, {DeviceType} }}";
}
