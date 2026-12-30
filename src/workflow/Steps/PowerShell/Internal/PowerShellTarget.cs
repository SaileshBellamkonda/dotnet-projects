// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Where a script runs and how the wrapper signs in there.</summary>
internal sealed record PowerShellTarget
{
	/// <summary>The connection type of PowerShell SSH remoting.</summary>
	public const string SSH_TYPE = "pssh";

	/// <summary>The connection type of WinRM remoting.</summary>
	public const string WINRM_TYPE = "winrm";

	public required string Type { get; init; }

	public required string Host { get; init; }

	public int Port { get; init; }

	public required string UserName { get; init; }

	public string? KeyFile { get; init; }

	public string? KnownHostsFile { get; init; }

	public string? Password { get; init; }

	public bool UseSsl { get; init; }

	/// <summary>Gets the values that must not show up in anything the step returns.</summary>
	public IReadOnlyList<string> SecretForms { get; init; } = [];

	// The settings hold the password, so the text form names the type only
	public override string ToString() => Type;
}
