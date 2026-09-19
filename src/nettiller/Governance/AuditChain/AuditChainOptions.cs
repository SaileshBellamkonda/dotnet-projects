// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The limit for the records of a hash-chained audit: how many audit events may wait for the chain, or be written, at once.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container, because the governance of a container does: they are the options without a name. The verbs of this package (<see cref="AuditChainBuilderExtensions.AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/>) bind them from the
/// configuration section <c>NetTiller:Governance:AuditChain</c> and validate them when the host starts, so an invalid value fails the start of the application with a message that names the option and its limits and never the value. The container must provide
/// <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does). The destination of the chain is not an option: it is a stream that the host opens in code, so a path cannot come from a configuration value that an untrusted source could write.
/// </para>
/// <para>
/// The sink writes one record at a time, in order, and appends it before the call that brought it returns, so the events that arrive while one is being written wait for their turn. The limit bounds those calls: when it is reached, the event of a start of an operation is refused at once,
/// so that a domain that fails closed refuses the operation instead of making it wait, and any other event is dropped at once and counted, so that an operation is not slowed. A record that is waiting is held in memory only: <b>being accepted is not being durable</b>, and the waiting records, with
/// the one that is being written, are lost when the process ends. The limit is a provisional default that the owner may change.
/// </para>
/// </remarks>
public sealed class AuditChainOptions
{
	/// <summary>The largest value the limit can take.</summary>
	internal const int LIMIT = 65536;

	/// <summary>Gets or sets the most audit events that may wait for the chain, or be written, at once.</summary>
	/// <value>From 1 to 65536. The default is 1024.</value>
	public int MaxPendingRecords { get; set; } = 1024;
}
