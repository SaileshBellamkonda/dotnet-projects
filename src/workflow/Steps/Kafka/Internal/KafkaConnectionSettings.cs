// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>What a connection of type <c>kafka</c> says about its cluster, with the secret references read.</summary>
/// <remarks>Not a record: the text of a record would hold the password.</remarks>
internal sealed class KafkaConnectionSettings
{
	/// <summary>Gets the brokers to reach first.</summary>
	public required string BootstrapServers { get; init; }

	/// <summary>Gets the protocol.</summary>
	public SecurityProtocol SecurityProtocol { get; init; }

	/// <summary>Gets the SASL mechanism, or <see langword="null"/> when the protocol uses no SASL.</summary>
	public SaslMechanism? SaslMechanism { get; init; }

	/// <summary>Gets the SASL user.</summary>
	public string? User { get; init; }

	/// <summary>Gets the SASL password.</summary>
	public string? Password { get; init; }

	/// <summary>Says whether a link opened with other settings still matches these.</summary>
	/// <param name="other">The settings the link was opened with.</param>
	/// <returns><see langword="true"/> when nothing differs.</returns>
	public bool SameAs(KafkaConnectionSettings? other)
		=> other is not null
			&& (BootstrapServers, SecurityProtocol, SaslMechanism, User, Password)
				== (other.BootstrapServers, other.SecurityProtocol, other.SaslMechanism, other.User, other.Password);
}
