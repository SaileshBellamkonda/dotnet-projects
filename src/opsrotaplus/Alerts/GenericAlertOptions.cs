// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>The JMESPath expressions that read a body of the generic format.</summary>
public sealed class GenericAlertOptions
{
	/// <summary>Gets or sets the key path.</summary>
	/// <value>The path of the field that identifies the problem, which deduplication needs.</value>
	public string KeyPath { get; set; } = string.Empty;

	/// <summary>Gets or sets the status path.</summary>
	/// <value>The path of the state. Without it, and when the body has no value there, the alert is firing.</value>
	public string? StatusPath { get; set; }

	/// <summary>Gets the resolved values.</summary>
	/// <value>The values of the state that mean resolved, compared without regard to case.</value>
	public IList<string> ResolvedValues { get; } = [];

	/// <summary>Gets or sets the labels path.</summary>
	/// <value>The path of an object whose members with a simple value become labels.</value>
	public string? LabelsPath { get; set; }

	/// <summary>Gets the labels.</summary>
	/// <value>Labels by name, each read through its own path.</value>
	public IDictionary<string, string> Labels { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets or sets the annotations path.</summary>
	/// <value>The path of an object whose members with a simple value become annotations.</value>
	public string? AnnotationsPath { get; set; }

	/// <summary>Gets the annotations.</summary>
	/// <value>Annotations by name, each read through its own path.</value>
	public IDictionary<string, string> Annotations { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets or sets the starts at path.</summary>
	/// <value>The path of the start time.</value>
	public string? StartsAtPath { get; set; }

	/// <summary>Gets or sets the ends at path.</summary>
	/// <value>The path of the end time.</value>
	public string? EndsAtPath { get; set; }

	/// <summary>Gets or sets the generator url path.</summary>
	/// <value>The path of the address of what raised the alert.</value>
	[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The value is a JMESPath expression, not an address.")]
	public string? GeneratorUrlPath { get; set; }
}
