// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The fixed credentials of the scripted devices. They are test data for a server that listens on the loopback interface only.
/// </summary>
internal static class ScriptedCredentials
{
	/// <summary>The default login user.</summary>
	public const string USER = "admin";

	/// <summary>The default login password.</summary>
	public const string PASSWORD = "l0gin";

	/// <summary>The enable secret of the scripted devices that have an enable mode.</summary>
	public const string SECRET = "s3cret";

	/// <summary>The user of the second credential domain.</summary>
	public const string LAB_USER = "labuser";

	/// <summary>The password of the second credential domain.</summary>
	public const string LAB_PASSWORD = "lab-pass-42";
}
