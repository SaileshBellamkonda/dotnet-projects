// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the tokens of logins, on real accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WindowsTokensTests
{
	// Both kinds of logon give a primary token of the account that acts as it.
	[Trait("Case", "TC-ACCOUNTS-163")]
	[Theory]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	[InlineData(true)]
	[InlineData(false)]
	public void LogOn_GivesATokenThatActsAsTheAccount(bool password)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		SshAccount found = account.Account;

		using SshWindowsLogon logon = password
			? SshWindowsTokens.LogOnWithPassword(found, account.Password)
			: SshWindowsTokens.LogOnWithoutPassword(found);

		Assert.False(logon.IsAdministrator);
		Assert.Equal(
			found.Id,
			WindowsIdentity.RunImpersonated(logon.Token, static () =>
			{
				using WindowsIdentity current = WindowsIdentity.GetCurrent();

				return current.User!.Value;
			}));
	}

	// A wrong password is refused with the error of the system.
	[Trait("Case", "TC-ACCOUNTS-164")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public void LogOn_WithAWrongPassword_IsRefused()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		SshAccount found = account.Account;

		IOException refused = Assert.Throws<IOException>(() => SshWindowsTokens.LogOnWithPassword(found, account.Password + "x"));

		// ERROR_LOGON_FAILURE.
		Assert.True(refused.HResult == 1326, refused.Message);
	}

	// A member of the administrators gets a token that can do nothing as an administrator, whichever way it logged on.
	[Trait("Case", "TC-ACCOUNTS-165")]
	[Theory]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	[InlineData(true)]
	[InlineData(false)]
	public void LogOn_OfAnAdministrator_IsLimited(bool password)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create(administrator: true);

		using SshWindowsLogon logon = password
			? SshWindowsTokens.LogOnWithPassword(account.Account, account.Password)
			: SshWindowsTokens.LogOnWithoutPassword(account.Account);

		Assert.True(logon.IsAdministrator);
		Assert.DoesNotContain(
			SshWindowsTokens.GroupsOf(logon.Token),
			static group => group.Sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) && (group.Attributes & 0x4) != 0);
		Assert.Equal([SshWindowsAccountsNative.SE_CHANGE_NOTIFY_PRIVILEGE], SshWindowsTokens.PrivilegesOf(logon.Token));
		Assert.True(SshWindowsTokens.IntegrityOf(logon.Token) <= 0x2000);
		string file = Path.Combine(Environment.SystemDirectory, "gbssh-" + Guid.NewGuid().ToString("N"));
		_ = Assert.Throws<UnauthorizedAccessException>(
			() => WindowsIdentity.RunImpersonated(logon.Token, () => File.WriteAllText(file, "")));
		Assert.False(File.Exists(file));
	}

	// The identity of a GSSAPI exchange (NTLM to this computer) becomes a token of the account, and of no other one.
	[Trait("Case", "TC-ACCOUNTS-166")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public void FromIdentity_OfAGssExchange_GivesTheTokenOfThatAccountOnly()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		using TestAccount other = TestAccount.Create();
		using NegotiateAuthentication client = new(new NegotiateAuthenticationClientOptions
		{
			Package = "NTLM",
			Credential = new NetworkCredential(account.Name, account.Password, Environment.MachineName),
			TargetName = "host/" + Environment.MachineName,
		});
		using NegotiateAuthentication server = new(new NegotiateAuthenticationServerOptions { Package = "NTLM" });
		byte[]? token = null;
		NegotiateAuthenticationStatusCode status = NegotiateAuthenticationStatusCode.ContinueNeeded;

		while (status == NegotiateAuthenticationStatusCode.ContinueNeeded)
		{
			byte[]? sent = client.GetOutgoingBlob(token, out NegotiateAuthenticationStatusCode clientStatus);
			Assert.True(clientStatus <= NegotiateAuthenticationStatusCode.ContinueNeeded, $"The client failed with {clientStatus}.");
			token = server.GetOutgoingBlob(sent, out status);
		}

		Assert.Equal(NegotiateAuthenticationStatusCode.Completed, status);
		WindowsIdentity identity = Assert.IsType<WindowsIdentity>(server.RemoteIdentity);

		using (SshWindowsLogon logon = SshWindowsTokens.FromIdentity(account.Account, identity))
		{
			Assert.False(logon.IsAdministrator);
		}

		_ = Assert.Throws<IOException>(() => SshWindowsTokens.FromIdentity(other.Account, identity));
	}
}
