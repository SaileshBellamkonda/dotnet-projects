// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What an <see cref="ICommandPolicy"/> may know about the request it judges: which client member was called, and the device, the credential domain and the transport the request is for.
/// </summary>
/// <remarks>
/// <para>
/// The client builds the context in the member that was called, after the target is resolved and the request is checked, and before the credentials are looked up, so the device type, the host and the port are the
/// ones the connection will use. The context holds the members of the <see cref="DeviceOperationContext"/> of the same call, without the bag in which filters keep state: a policy decides from the request alone and cannot change
/// what the filters see. It carries no credential and no command text (the commands are the other argument of <see cref="ICommandPolicy.Evaluate"/>); <see cref="ToString"/> prints the kind and the device type only.
/// </para>
/// <para>
/// The context is immutable: every member is set when it is created. The members are added to over time, so create it with an object initializer, never with a positional constructor.
/// </para>
/// <para>
/// A record, like the other data types of governance, so that two contexts with equal members are equal and a test or an adapter can derive one with a <see langword="with"/> expression. The members are compared as values,
/// the actor by its identity and its roles. <see cref="ToString"/> is written by hand, because the text that a record prints by default would list the host, the identity and the actor.
/// </para>
/// </remarks>
/// <seealso cref="ICommandPolicy"/>
/// <seealso cref="DeviceOperationContext"/>
public sealed record PolicyContext
{
	private readonly ReasonCodeList _approved;

	/// <summary>Gets the client member that was called.</summary>
	/// <value>The operation of the call. A policy sees the kinds that send a command of the caller:
	/// <see cref="DeviceOperationKind.SendCommand"/>, <see cref="DeviceOperationKind.SendCommands"/>,
	/// <see cref="DeviceOperationKind.SendConfig"/> and <see cref="DeviceOperationKind.GetConfig"/>. A write gate
	/// (<see cref="WriteGateRequest.Operation"/>) is given the same context for the call whose session it serves, whatever
	/// its kind, <see cref="DeviceOperationKind.Execute"/> and the opening of a session included.</value>
	public required DeviceOperationKind Kind { get; init; }

	/// <summary>Gets the resolved host of the device.</summary>
	/// <value>The host name or address the connection will use.</value>
	public required string Host { get; init; }

	/// <summary>Gets the resolved TCP port.</summary>
	/// <value>A port from 1 to 65535.</value>
	public required int Port { get; init; }

	/// <summary>Gets the resolved device type.</summary>
	/// <value>The registry key of the platform, for example <c>cisco_ios</c>: the base key, the same for every session protocol the platform is reached over.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the identity of the device.</summary>
	/// <value><see cref="DeviceKey"/> when the target has one, else <c>host:port</c>. It names a device, so do not use it as a metric tag.</value>
	public required string Identity { get; init; }

	/// <summary>Gets the device key of the target.</summary>
	/// <value>The key the caller gave to <see cref="DeviceTarget.DeviceKey"/>, or <see langword="null"/>.</value>
	public string? DeviceKey { get; init; }

	/// <summary>Gets the credential domain of the client that made the call.</summary>
	/// <value>The service key the client was registered under, or <see langword="null"/> for the default domain.</value>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the key of the session protocol of the credential domain that made the call.</summary>
	/// <value>The <see cref="TransportDescriptor.Key"/> of the protocol, for example <c>ssh</c>, or <see langword="null"/> when the transport is not known.</value>
	public string? TransportName { get; init; }

	/// <summary>Gets the number of command or configuration lines the call carries.</summary>
	/// <value>Zero for a batch with no command; the count does not include the configuration mode command that the caller chose, which is the first item of the list the policy judges.</value>
	public int CommandCount { get; init; }

	/// <summary>Gets the name of the typed operation.</summary>
	/// <value>The <see cref="DeviceOperationContext.OperationName"/> of the call, or <see langword="null"/> for an operation of the command line.</value>
	/// <exception cref="ArgumentException">The value being set is outside the grammar of operation names; the message does not repeat it.</exception>
	public string? OperationName
	{
		get;
		init => field = value is null ? null : OperationNames.Check(value);
	}

	/// <summary>Gets the kind of access that the operation needs.</summary>
	/// <value>The <see cref="DeviceOperationContext.Access"/> of the call; <see cref="DeviceOperationAccess.Unspecified"/> by default, which a policy treats as a write.</value>
	public DeviceOperationAccess Access { get; init; }

	/// <summary>Gets the key of the protocol that carries the operation.</summary>
	/// <value>The <see cref="DeviceOperationContext.Protocol"/> of the call, or <see langword="null"/>.</value>
	/// <exception cref="ArgumentException">The value being set is not a protocol key; the message does not repeat it.</exception>
	public string? Protocol
	{
		get;
		init => field = value is null ? null : ProtocolKeys.Require(value, nameof(Protocol));
	}

	/// <summary>Gets the actor of the call.</summary>
	/// <value>The actor that the client resolved for the call, once the target was resolved and the request checked (the target, then the ambient scope, then the provider), or <see langword="null"/> when the caller is anonymous. The actor is asserted by the caller and not verified.</value>
	public OperationActor? Actor { get; init; }

	/// <summary>Gets the reason codes whose approval was given for the call.</summary>
	/// <value>The codes under which a command policy answered <see cref="CommandPolicyDecision.RequireApproval"/> for the
	/// call and that every approval hook then allowed and confirmed, as a read-only list; empty for a call that needed no
	/// approval, for a call whose approval has not been given yet (a policy that is asked at the preflight sees an empty
	/// list), and for a call that is judged by a write gate with no policy asked first, such as the commands of a
	/// caller-defined operation or of an open session. A write gate reads it to tell a write whose approval was given from
	/// one that nobody was asked about: it allows a write that needs approval only when the code of that write is in the
	/// list.</value>
	/// <exception cref="ArgumentNullException">The value being set, or one of its codes, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code being set is outside the grammar of <see cref="ApprovalDecision"/>; the message does not repeat it.</exception>
	public IReadOnlyList<string> ApprovedReasonCodes
	{
		get => _approved.Items;
		init => _approved = ReasonCodeList.Of(value);
	}

	/// <summary>Creates the context of a policy from the operation context of the same call.</summary>
	/// <param name="operation">The operation context that the client built for the call.</param>
	/// <returns>The context, a snapshot of the members of <paramref name="operation"/> that a policy may see.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	internal static PolicyContext From(DeviceOperationContext operation)
	{
		ArgumentNullException.ThrowIfNull(operation);

		return new PolicyContext
		{
			Kind = operation.Kind,
			Host = operation.Host,
			Port = operation.Port,
			DeviceType = operation.DeviceType,
			Identity = operation.Identity,
			DeviceKey = operation.DeviceKey,
			CredentialDomain = operation.CredentialDomain,
			TransportName = operation.TransportName,
			CommandCount = operation.CommandCount,
			OperationName = operation.OperationName,
			Access = operation.Access,
			Protocol = operation.Protocol,
			Actor = operation.Actor,
			ApprovedReasonCodes = operation.ApprovedReasonCodes,
		};
	}

	/// <inheritdoc/>
	public override string ToString() => $"PolicyContext {{ {Kind}, {DeviceType} }}";
}
