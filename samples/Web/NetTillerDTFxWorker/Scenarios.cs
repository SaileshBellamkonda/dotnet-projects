// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTillerDTFxWorker;

/// <summary>
/// Builds the orchestration inputs of the demonstration scenarios for the <c>linux</c> driver.
/// </summary>
/// <remarks>
/// <para>
/// Inputs carry names, hosts, commands and patterns only. Credentials never travel through an orchestration: they come from the
/// <see cref="NetTillerOptions"/> of the target's service key on the worker.
/// </para>
/// <para>
/// The <c>linux</c> driver cannot save, and the running-configuration command <c>Program.cs</c> registers for it reads
/// <c>sshd_config</c>, not the file the push edits, so the push scenarios turn off the before/after capture and the save; on a
/// network platform (for example <c>cisco_ios</c>) leave the defaults on.
/// </para>
/// </remarks>
internal static class Scenarios
{
	/// <summary>The file the push scenarios manage on the device.</summary>
	private const string CONFIG_FILE = "/tmp/nt-sample.conf";

	/// <summary>The line the push writes, and that the verification expects.</summary>
	private const string BANNER_LINE = "banner=nettiller";

	/// <summary>Command output that marks a failed command on Linux (no driver defines a default error pattern).</summary>
	private const string ERROR_PATTERN = "(?i)command not found|no such file|permission denied";

	/// <summary>A short retry policy so the retry behaviour is visible in seconds: 3 attempts, 2 s then 4 s apart.</summary>
	private static readonly DeviceRetryPolicyV2 _retry = new()
	{
		MaxAttempts = 3,
		FirstInterval = TimeSpan.FromSeconds(2),
		MaxInterval = TimeSpan.FromSeconds(10),
	};

	/// <summary>Builds the input of O2, <c>NetTiller/Device/RunCommands</c>.</summary>
	/// <param name="target">The device.</param>
	/// <returns>The input.</returns>
	/// <remarks>
	/// <para>The last command prints far more than <c>MaxOutputLength</c>, so the result shows the truncation flag.</para>
	/// <para>Every command only reads, and the input declares it (<c>Intent</c>), so a read that timed out is run again under the retry policy.</para>
	/// </remarks>
	public static DeviceRunInputV2 Run(DeviceTargetV2 target)
		=> new(target, new CommandRunSpecV2(["hostname", "uname -sr", "echo nettiller-$((40+2))", "seq 1 20000"]) { ErrorPattern = ERROR_PATTERN, Intent = DeviceCommandIntent.ReadOnly })
		{
			Retry = _retry,
		};

	/// <summary>Builds the input of O3, <c>NetTiller/Fleet/RunCommands</c>.</summary>
	/// <param name="targets">The devices.</param>
	/// <returns>The input.</returns>
	/// <remarks>Both commands only read, and the input declares it, like <see cref="Run"/>.</remarks>
	public static FleetRunInputV2 Fleet(IReadOnlyList<DeviceTargetV2> targets)
		=> new(targets, new CommandRunSpecV2(["hostname", "uname -sr"]) { ErrorPattern = ERROR_PATTERN, Intent = DeviceCommandIntent.ReadOnly })
		{
			MaxParallel = 2,
			Retry = _retry,
		};

	/// <summary>Builds the input of O4, <c>NetTiller/Config/Backup</c>.</summary>
	/// <param name="target">The device.</param>
	/// <returns>The input.</returns>
	public static ConfigBackupInputV2 Backup(DeviceTargetV2 target) => new(target) { Retry = _retry };

	/// <summary>Builds the input of O6, <c>NetTiller/Config/Push</c>: guard, apply, verify and rollback.</summary>
	/// <param name="target">The device; its credential domain needs the sudo password as <c>PrivilegedModeSecret</c>, because Linux "configuration mode" is <c>sudo -s</c>.</param>
	/// <param name="unverifiable">
	/// <see langword="false"/> for a push that verifies (and is skipped when the guard sees the change is already there);
	/// <see langword="true"/> for one whose verification can never pass, so the rollback commands run.
	/// </param>
	/// <returns>The input.</returns>
	public static ConfigPushInputV2 Push(DeviceTargetV2 target, bool unverifiable)
		=> new(target, new ConfigChangeV2([$"echo '{BANNER_LINE}' > {CONFIG_FILE}"])
		{
			// Skip the change when the file already holds the line (the outcome is AlreadyApplied). An unverifiable push has no guard, so it always applies.
			Guard = unverifiable ? null : new DeviceConfigGuardV2($"cat {CONFIG_FILE} 2>/dev/null; true", SkipIfMatches: $"^{BANNER_LINE}$"),
			Verify = new ConfigVerifyV2([$"cat {CONFIG_FILE}"], [unverifiable ? "^banner=never-written$" : $"^{BANNER_LINE}$"])
			{
				Timeout = TimeSpan.FromSeconds(10),
				Interval = TimeSpan.FromSeconds(2),
			},
			RollbackCommands = [$"rm -f {CONFIG_FILE}"],
			ErrorPattern = ERROR_PATTERN,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		})
		{
			Retry = _retry,
		};
}
