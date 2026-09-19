// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The registrations that the verb of the hash-chained audit made in a service collection, kept in the collection itself, so that the verb that removes the audit takes out exactly those and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A registration cannot always be found by its type (the validation of the options at the start of the host is registered as a factory, which no type identifies), and a removal by service type would take out registrations that other packages made, among them the audit sinks of
/// other packages. The set is therefore recorded when the registrations are made: <see cref="AuditChainBuilderExtensions.AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/> adds the descriptors it made to <see cref="Descriptors"/>, and
/// <see cref="AuditChainBuilderExtensions.RemoveHashChainedAudit"/> removes those descriptors, by reference, and then this object. The presence of this object in the collection is also how a second addition knows that the audit has been added.
/// </para>
/// <para>
/// The object also keeps the destination and the head that the first call gave, so that a second call that asks for another destination or another head is recognized, and is a problem of the feature log, while a second call that asks for the same changes nothing.
/// </para>
/// </remarks>
internal sealed class ChainRegistrations(Func<Stream> destination, AuditChainHead head)
{
	/// <summary>Gets the descriptors that the verb made and that the removal takes out again.</summary>
	/// <value>The descriptors, in the order they were registered. Registrations that are shared with other packages and are registered once for everyone (the open generic services of the options, the startup validator) are not in the list.</value>
	internal List<ServiceDescriptor> Descriptors { get; } = [];

	/// <summary>Tells whether a call of the verb asks for what the first call asked for.</summary>
	/// <param name="other">The destination of the call.</param>
	/// <param name="otherHead">The head of the call, <see cref="AuditChainHead.Genesis"/> for the overload that gives none.</param>
	/// <returns><see langword="true"/> when the destination is the same delegate (the same method on the same target) and the head is equal.</returns>
	internal bool Matches(Func<Stream> other, AuditChainHead otherHead) => destination.Equals(other) && head == otherHead;
}
