// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// One <c>rpc-error</c> of a reply. Every text is the device's, so none of it belongs in a log or in the message of an exception.
/// </summary>
/// <remarks>Specification: RFC 6241 section 4.3 and appendix A.</remarks>
public sealed record NetConfRpcError
{
	/// <summary>Gets the layer the error belongs to.</summary>
	/// <value>The <c>error-type</c>, such as <c>protocol</c> or <c>application</c>.</value>
	public string? Type { get; init; }

	/// <summary>Gets the condition.</summary>
	/// <value>The <c>error-tag</c>, such as <c>lock-denied</c>.</value>
	public string? Tag { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value><see cref="NetConfErrorSeverity.Error"/> by default.</value>
	public NetConfErrorSeverity Severity { get; init; }

	/// <summary>Gets the condition as the data model names it.</summary>
	/// <value>The <c>error-app-tag</c>.</value>
	public string? AppTag { get; init; }

	/// <summary>Gets the node the error is about.</summary>
	/// <value>The <c>error-path</c>.</value>
	public string? Path { get; init; }

	/// <summary>Gets the description of the device.</summary>
	/// <value>The <c>error-message</c>.</value>
	public string? Message { get; init; }

	internal uint? LockOwner { get; init; }

	/// <inheritdoc/>
	public override string ToString() => $"NetConfRpcError {{ Severity = {Severity} }}";
}
