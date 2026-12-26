#nullable enable

using System;
using System.IO;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// Where the distribution is made from and where it lives.
/// </summary>
/// <param name="Folder">The folder of the user that holds the downloads, the lock and the disk of the distribution.</param>
/// <param name="Name">The name of the distribution.</param>
/// <param name="Rootfs">The root file system.</param>
internal sealed record WslDistributionOptions(string Folder, string Name, WslArtifact Rootfs)
{
	private const string AlpineVersion = "3.22.8";

	private static readonly WslArtifact Alpine = new(
		new Uri($"https://dl-cdn.alpinelinux.org/alpine/v3.22/releases/x86_64/alpine-minirootfs-{AlpineVersion}-x86_64.tar.gz"),
		"2d7f46af9b7e86ad64ebeba3fe9b75b62dd5b259e708afb2ab21268f627696e5");

	/// <summary>
	/// Creates the options for the pinned root file system, in the local application data of the user.
	/// </summary>
	/// <returns>The options.</returns>
	public static WslDistributionOptions CreateDefault()
	{
		string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "GoldBull", "Berth", "wsl");

		return new WslDistributionOptions(folder, $"berth-alpine-{AlpineVersion}", Alpine);
	}

	/// <summary>
	/// Gets the longest time making and starting the distribution may take.
	/// </summary>
	/// <value>Ten minutes unless set.</value>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Gets the longest time Docker may take to answer after its start.
	/// </summary>
	/// <value>One minute unless set.</value>
	public TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>
	/// Gets the time between two checks whether Docker answers.
	/// </summary>
	/// <value>Half a second unless set.</value>
	public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);

	/// <summary>
	/// Gets the reader of the environment variables.
	/// </summary>
	/// <value>The environment of the process unless set.</value>
	public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;
}
