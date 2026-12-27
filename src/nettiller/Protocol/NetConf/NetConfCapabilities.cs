// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// What a device said it can do in its <c>hello</c>.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 8.1 to 8.9.</remarks>
public sealed record NetConfCapabilities
{
	/// <summary>Gets the capability URIs of the device.</summary>
	/// <value>The URIs as the device sent them; empty by default.</value>
	public IReadOnlyList<string> Capabilities { get; init; } = [];

	/// <summary>Gets the identifier of the session on which the device sent them.</summary>
	/// <value>The <c>session-id</c>.</value>
	public uint SessionId { get; init; }

	/// <summary>Gets a value indicating whether the device has a candidate datastore.</summary>
	/// <value><see langword="true"/> with <c>:candidate</c>.</value>
	public bool SupportsCandidate { get; init; }

	/// <summary>Gets a value indicating whether the running datastore can be edited.</summary>
	/// <value><see langword="true"/> with <c>:writable-running</c>.</value>
	public bool SupportsWritableRunning { get; init; }

	/// <summary>Gets a value indicating whether a commit can wait for its confirmation.</summary>
	/// <value><see langword="true"/> with <c>:confirmed-commit:1.1</c>.</value>
	public bool SupportsConfirmedCommit { get; init; }

	/// <summary>Gets a value indicating whether the device validates a configuration.</summary>
	/// <value><see langword="true"/> with <c>:validate</c>.</value>
	public bool SupportsValidate { get; init; }

	/// <summary>Gets a value indicating whether a failed edit can be rolled back.</summary>
	/// <value><see langword="true"/> with <c>:rollback-on-error</c>.</value>
	public bool SupportsRollbackOnError { get; init; }

	/// <summary>Gets a value indicating whether the device has a startup datastore.</summary>
	/// <value><see langword="true"/> with <c>:startup</c>.</value>
	public bool SupportsStartup { get; init; }

	/// <summary>Gets a value indicating whether the device takes XPath filters.</summary>
	/// <value><see langword="true"/> with <c>:xpath</c>.</value>
	public bool SupportsXPath { get; init; }
}
