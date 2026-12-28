// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The process of a logged-in account that runs its programs, as the login started it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="Channel">The channel to the process. The login owns it and closes it when it is disposed of.</param>
/// <param name="Environment">The variables the login of the system set, such as those of PAM.</param>
public sealed record SshAccountProcess(Stream Channel, IReadOnlyDictionary<string, string> Environment)
{
	/// <summary>The name of the role the process runs.</summary>
	public const string ROLE = "user";
}
