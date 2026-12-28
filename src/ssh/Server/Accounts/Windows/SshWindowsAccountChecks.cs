// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>What the account database says of a login, whatever proved who the user is.</summary>
/// <remarks>
/// <para>
/// A disabled, locked or expired account and an expired password are refused. A logon without a password succeeds although
/// the password has expired, so this is asked for every login. An account of a domain is asked of a controller of it. An
/// account that cannot be asked about is refused.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsAccountChecks
{
	/// <summary>Says why an account may not log in.</summary>
	/// <param name="account">The account.</param>
	/// <param name="now">The time now.</param>
	/// <returns>The reason, or <see langword="null"/> when it may.</returns>
	public static string? FindRefusal(SshAccount account, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(account);
		int separator = account.Name.IndexOf('\\', StringComparison.Ordinal);
		string name = account.Name[(separator + 1)..];
		nint controller = 0;
		nint buffer = 0;

		try
		{
			if (separator >= 0)
			{
				int found = GetDomainController(server: null, account.Name[..separator], out controller);

				if (found != 0)
				{
					return Describe("NetGetDCName", found);
				}
			}

			int error = GetUser(controller == 0 ? null : Marshal.PtrToStringUni(controller), name, level: 3, out buffer);

			if (error != 0)
			{
				return Describe("NetUserGetInfo", error);
			}

			UserInformation user = Marshal.PtrToStructure<UserInformation>(buffer);

			return Refusal(user.Flags, user.AccountExpires, user.PasswordExpired != 0, now);
		}
		finally
		{
			if (buffer != 0)
			{
				_ = Free(buffer);
			}

			if (controller != 0)
			{
				_ = Free(controller);
			}
		}
	}

	// UF_ flags, seconds since 1970 (TIMEQ_FOREVER for never) and the password_expired member of USER_INFO_3.
	internal static string? Refusal(uint flags, uint accountExpires, bool passwordExpired, DateTimeOffset now) =>
		(flags & UF_ACCOUNTDISABLE) != 0 ? "The account is disabled."
		: (flags & UF_LOCKOUT) != 0 ? "The account is locked out."
		: accountExpires != TIMEQ_FOREVER && accountExpires <= now.ToUnixTimeSeconds() ? "The account has expired."
		: passwordExpired || (flags & UF_PASSWORD_EXPIRED) != 0 ? "The password has expired."
		: null;
}
