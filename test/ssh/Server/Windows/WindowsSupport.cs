// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>What the Windows tests share.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class WindowsSupport
{
	private const string HOST = "GoldBull.Ssh.SeparationHost";

	/// <summary>Gets the separation test host, which a network process is started from.</summary>
	/// <value>The full path of the executable.</value>
	public static string Host => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? HOST + ".exe" : HOST);

	public static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");

	// The CI step for these runs as SYSTEM and fails on a skip.
	public static void SkipUnlessSystem()
	{
		SkipUnlessWindows();

		if (OperatingSystem.IsWindows())
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			Assert.SkipUnless(identity.IsSystem, "Runs as SYSTEM.");
		}
	}

	/// <summary>Logs on a built-in service account, which has no password, as SYSTEM may.</summary>
	/// <param name="name">LocalService or NetworkService.</param>
	/// <returns>The token of the logon.</returns>
	[SupportedOSPlatform("windows")]
	public static SafeAccessTokenHandle LogOnService(string name)
	{
		Assert.True(SshWindowsSeparationNative.LogonUser(
			name,
			"NT AUTHORITY",
			password: null,
			SshWindowsSeparationNative.LOGON32_LOGON_SERVICE,
			SshWindowsSeparationNative.LOGON32_PROVIDER_DEFAULT,
			out SafeAccessTokenHandle token));

		return token;
	}
}
