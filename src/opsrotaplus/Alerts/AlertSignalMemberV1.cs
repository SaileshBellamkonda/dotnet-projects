// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>One alert inside a delivery.</summary>
public sealed record AlertSignalMemberV1
{
	/// <summary>Gets the fingerprint.</summary>
	/// <value>The sender's identity of the alert, or <see langword="null"/> when it sent none.</value>
	public string? Fingerprint { get; init; }

	/// <summary>Gets the status.</summary>
	/// <value>The state of this alert.</value>
	public required AlertSignalStatusV1 Status { get; init; }

	/// <summary>Gets the labels.</summary>
	/// <value>The labels of this alert.</value>
	public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the annotations.</summary>
	/// <value>The annotations of this alert.</value>
	public IReadOnlyDictionary<string, string> Annotations { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the starts at.</summary>
	/// <value>The time the problem started by the sender's clock, or <see langword="null"/> when it sent none.</value>
	public DateTimeOffset? StartsAt { get; init; }

	/// <summary>Gets the ends at.</summary>
	/// <value>The time the problem ended by the sender's clock, or <see langword="null"/> when it sent none.</value>
	public DateTimeOffset? EndsAt { get; init; }

	/// <summary>Gets the generator url.</summary>
	/// <value>An <c>http</c> or <c>https</c> address of what raised the alert, or <see langword="null"/>.</value>
	[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The text goes into the alert data as it is.")]
	[JsonPropertyName("generatorURL")]
	public string? GeneratorUrl { get; init; }
}
