// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's approval and command policy for writes over NETCONF. As an approval hook it lets a write go on only for a host of
/// <c>Sample:NetConf:ChangeApprovedHosts</c>; as a session write gate it applies <see cref="CommandPolicy.AllowsNetConfWrite"/> to the intent text of each write.
/// </summary>
/// <remarks>
/// Both are asked before a connection is opened, so a refusal means that nothing was sent. The configured list stands in for a change ticket
/// or a second person. This is demo policy, not a security boundary.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed class NetConfChangeControl(IOptionsMonitor<SampleOptions> options) : IApprovalHook, ISessionWriteGate
{
	/// <summary>The start of every reason code of a refusal; the code is part of the message of the exception that reaches the caller.</summary>
	public const string REASON_PREFIX = "sample.netconf.";

	private const string PROTOCOL = "netconf-tls";

	private const string INTENT_PREFIX = "netconf ";

	/// <inheritdoc/>
	public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		// A hook sees every operation of the domain: everything but a NETCONF write is left to the others.
		bool approved = !string.Equals(context.Protocol, PROTOCOL, StringComparison.Ordinal)
			|| context.Access == DeviceOperationAccess.Read
			|| options.CurrentValue.NetConf.ChangeApprovedHosts.Contains(context.Host, StringComparer.OrdinalIgnoreCase);

		return ValueTask.FromResult(approved ? ApprovalDecision.Allow() : ApprovalDecision.Deny($"{REASON_PREFIX}change-not-approved"));
	}

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		IEnumerable<string> allowed = options.CurrentValue.NetConf.AllowedElements;
		bool refused = request.Writes.Any(write => write.Text.StartsWith(INTENT_PREFIX, StringComparison.Ordinal) && !CommandPolicy.AllowsNetConfWrite(write.Text, allowed));

		return ValueTask.FromResult(refused ? CommandPolicyDecision.Deny($"{REASON_PREFIX}write-refused") : CommandPolicyDecision.Allow());
	}
}
