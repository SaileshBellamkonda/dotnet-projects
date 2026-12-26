// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts.Linux;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>Keeps a server with operating system accounts from starting when its service account cannot be used.</summary>
/// <remarks>Unknown names are looked up as that account. Specification: none (GoldBull design).</remarks>
internal sealed class SshAccountsStartCheck(string optionsName, IOptionsMonitor<SshOperatingSystemAccountOptions> accounts)
	: IValidateOptions<SshServerOptions>
{
	public ValidateOptionsResult Validate(string? name, SshServerOptions options)
	{
		if (name != optionsName)
		{
			return ValidateOptionsResult.Skip;
		}

		List<string> failures = [];

		if (OperatingSystem.IsLinux())
		{
			string service = accounts.Get(optionsName).ServiceAccount;

			if (!SshLinuxAccountProvider.IsAccountName(service) || SshLinuxAccountProvider.Find(service) is not { Id: not "0" })
			{
				failures.Add($"The service account '{service}' does not exist or is privileged.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
