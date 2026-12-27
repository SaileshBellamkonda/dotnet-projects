// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>How <see cref="WorkflowHistory.Save"/> writes a history.</summary>
public sealed class WorkflowHistorySaveOptions
{
	/// <summary>Gets or sets a value indicating whether the values of secret properties are masked.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool Redact { get; set; } = true;

	/// <summary>Gets the names of the properties whose values are masked, to add to or remove from.</summary>
	/// <value>
	/// <c>password</c>, <c>secret</c>, <c>token</c>, <c>apikey</c>, <c>authorization</c> and <c>connectionstring</c>.
	/// A property matches when its whole name is one of these, in any case.
	/// </value>
	public ISet<string> SecretPropertyNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"password",
		"secret",
		"token",
		"apikey",
		"authorization",
		"connectionstring",
	};
}
