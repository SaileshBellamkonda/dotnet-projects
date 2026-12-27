// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>The SYSTEM test runner runs its tests as SYSTEM.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class SystemSmokeTests
{
	/// <summary>TC-WINDOWS-001: the runner of the privileged tests runs them as SYSTEM.</summary>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-001")]
	public void SystemSmoke_Identity_IsSystem()
	{
		WindowsSupport.SkipUnlessSystem();

		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		Assert.True(identity.IsSystem);
	}
}
