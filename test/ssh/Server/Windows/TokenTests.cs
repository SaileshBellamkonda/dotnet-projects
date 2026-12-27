// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>The token of a network process.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class TokenTests
{
	/// <summary>TC-WINDOWS-002: the token is LocalService at low integrity with no privilege but traversal.</summary>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-002")]
	public void Token_Created_HasTheMinimum()
	{
		WindowsSupport.SkipUnlessSystem();

		using SafeAccessTokenHandle token = SshWindowsToken.Create();
		using WindowsIdentity identity = new(token.DangerousGetHandle());

		Assert.True(identity.User!.IsWellKnown(WellKnownSidType.LocalServiceSid));
		Assert.True(SshWindowsToken.IsNetworkToken(token));
	}

	/// <summary>TC-WINDOWS-003: the token of the server itself is refused as that of a network process.</summary>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-003")]
	public void Token_OfTheServer_IsNotOne()
	{
		WindowsSupport.SkipUnlessSystem();

		string? refusal = SshWindowsToken.CurrentRefusal();

		Assert.NotNull(refusal);
		Assert.Contains("User S-1-5-18;", refusal, StringComparison.Ordinal);
	}
}
