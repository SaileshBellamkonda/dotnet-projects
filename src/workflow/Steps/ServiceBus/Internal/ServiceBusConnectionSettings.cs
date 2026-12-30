// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>What a connection of type <c>servicebus</c> says about its Service Bus, with the secret references read.</summary>
/// <remarks>Not a record: the text of a record would hold the connection string.</remarks>
internal sealed class ServiceBusConnectionSettings
{
	/// <summary>Gets the connection string, or <see langword="null"/> when the connection names a namespace.</summary>
	public string? ConnectionString { get; init; }

	/// <summary>Gets the fully qualified namespace, or <see langword="null"/> when the connection has a connection string.</summary>
	public string? Namespace { get; init; }

	/// <summary>Gets the credential that goes with <see cref="Namespace"/>.</summary>
	public TokenCredential? Credential { get; init; }

	/// <summary>Says whether a link opened with other settings still matches these.</summary>
	/// <param name="other">The settings the link was opened with.</param>
	/// <returns><see langword="true"/> when the connection string and the namespace are the same.</returns>
	/// <remarks>The credential is left out: it renews itself, and a host may hand out a new instance on every call.</remarks>
	public bool SameAs(ServiceBusConnectionSettings? other)
		=> other is not null && (ConnectionString, Namespace) == (other.ConnectionString, other.Namespace);
}
