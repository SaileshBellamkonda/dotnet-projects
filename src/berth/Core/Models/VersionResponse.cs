#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the version of the container runtime.
/// </summary>
/// <remarks>
/// A runtime that does not report a value leaves it <see langword="null" />.
/// </remarks>
[PublicAPI]
public sealed class VersionResponse
{
	/// <summary>
	/// Gets or sets the API version.
	/// </summary>
	/// <value>The API version. The default is <see langword="null" />.</value>
	public string? APIVersion { get; set; }

	/// <summary>
	/// Gets or sets the operating system of the runtime.
	/// </summary>
	/// <value>The operating system of the runtime. The default is <see langword="null" />.</value>
	public string? Os { get; set; }

	/// <summary>
	/// Gets or sets the CPU architecture of the runtime.
	/// </summary>
	/// <value>The CPU architecture of the runtime. The default is <see langword="null" />.</value>
	public string? Arch { get; set; }
}
