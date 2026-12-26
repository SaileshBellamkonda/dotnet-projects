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

	// Accounts of one test each, so that a line that another session writes late does not count for it.
	public const string GIVEN_UP = "goldbull-late";
	public const string KILLED = "goldbull-killed";

	/// <summary>The account of the test that stops a server, for the same reason.</summary>
	public const string STOPPED = "goldbull-stopped";

	/// <summary>A file that makes the session module of the test service slow to open.</summary>
	public const string SLOW_OPEN = "/tmp/goldbull-slow-open";

	/// <summary>A file that makes it slow to close.</summary>
	public const string SLOW_CLOSE = "/tmp/goldbull-slow-close";

	private const string RECORD = "/var/log/goldbull-pam.log";

	/// <summary>Makes the session module slow until the result is disposed of.</summary>
	public static IDisposable Slow(string flag)
	{
		File.WriteAllText(flag, "");

		return new Flag(flag);
	}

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

	private sealed class Flag(string path) : IDisposable
	{
		public void Dispose() => File.Delete(path);
	}
}
