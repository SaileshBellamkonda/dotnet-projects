// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>What the session module of the test service recorded, and the accounts of the login tests.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal static class PamSessions
{
	/// <summary>The password container-setup.sh gives the accounts of the login tests.</summary>
	public const string PASSWORD = "Correct-horse-1";

	public const string USER = "goldbull-pam";
	public const string EXPIRED_PASSWORD = "goldbull-expired";
	public const string EXPIRED_ACCOUNT = "goldbull-stale";
	public const string LOCKED = "goldbull-locked";
	public const string EMPTY = "goldbull-empty";
	public const string CLOSED_SHELL = "goldbull-closed";

	private const string RECORD = "/var/log/goldbull-pam.log";

	public static void Clear() => File.Delete(RECORD);

	public static string[] Lines() => File.Exists(RECORD) ? File.ReadAllLines(RECORD) : [];

	/// <summary>Waits for a line, which the helper writes after the server is done with the connection.</summary>
	public static async Task WaitForAsync(string line)
	{
		Stopwatch waited = Stopwatch.StartNew();

		while (!Lines().Contains(line, StringComparer.Ordinal) && waited.Elapsed < TimeSpan.FromSeconds(20))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
		}

		Assert.Contains(line, Lines());
	}
}
