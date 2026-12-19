// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the gate reads the patterns that the descriptors of the experimental endpoint model declare

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The session write gate that refuses a typed operation by its name: a name that a pattern of
/// <see cref="DeviceEndpointDescriptor.DangerousOperations"/> of its protocol matches, in the credential domain of the call.
/// </summary>
/// <remarks>
/// <para>
/// A pattern is a glob over the segments of a name, which a dot separates. <c>*</c> stands for any characters inside one segment,
/// a trailing <c>.*</c> for one segment or more, and every other character for itself, case included.
/// </para>
/// <para>
/// Only a write with an operation name and a protocol is judged, so a command line, which has neither, is left to
/// <see cref="DangerousCommandWriteGate"/>. A protocol or a domain that declares no pattern is allowed. Every kind of write is judged, a commit
/// and a file transfer included, because the name of the operation is matched and not the text of the write.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the factory that registers it as an implementation of ISessionWriteGate, so it is not actually unused.")]
internal sealed class DangerousOperationWriteGate(IServiceProvider services) : ISessionWriteGate
{
	private static readonly CommandPolicyDecision _allowed = CommandPolicyDecision.Allow();

	private static readonly CommandPolicyDecision _denied = CommandPolicyDecision.Deny(DangerousCommandPolicy.DENIED_CODE);

	/// <inheritdoc />
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The registry is asked for at each call: the gate is shared by every credential domain, and each domain has a registry of its own.
		bool dangerous = request.Operation is { OperationName: { } name, Protocol: { } protocol } operation
			&& services.GetKeyedService<IDeviceEndpointRegistry>(operation.CredentialDomain) is { } registry
			&& registry.TryGet(protocol, out DeviceEndpointDescriptor? descriptor)
			&& descriptor.DangerousOperations.Any(pattern => Matches(pattern, name));

		return ValueTask.FromResult(dangerous ? _denied : _allowed);
	}

	private static bool Matches(string pattern, string name)
	{
		bool takesTheRest = pattern.EndsWith(".*", StringComparison.Ordinal);
		string head = Regex.Escape(takesTheRest ? pattern[..^2] : pattern).Replace(@"\*", "[^.]*", StringComparison.Ordinal);
		string tail = takesTheRest ? @"\..+" : string.Empty;

		// The engine without backtracking takes a time in proportion to the name, whatever the pattern is.
		return Regex.IsMatch(name, $@"\A{head}{tail}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
	}
}
