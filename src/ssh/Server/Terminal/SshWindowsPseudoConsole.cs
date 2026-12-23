// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>A pseudoconsole, closed once.</summary>
/// <remarks>
/// <para>
/// Before Windows 11 24H2 closing waits until the console's output was read to its end, so it is never done on the
/// thread that reads it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsPseudoConsole : SafeHandleZeroOrMinusOneIsInvalid
{
	public SshWindowsPseudoConsole(nint console)
		: base(ownsHandle: true) => SetHandle(console);

	protected override bool ReleaseHandle()
	{
		SshWindowsNative.ClosePseudoConsole(handle);

		return true;
	}
}
