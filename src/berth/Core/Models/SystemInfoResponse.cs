#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the host of the container runtime.
/// </summary>
/// <remarks>
/// A runtime that does not report a value leaves it <see langword="null" />.
/// </remarks>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class SystemInfoResponse
{
	/// <summary>
	/// Gets or sets the address of the default registry.
	/// </summary>
	/// <value>The address of the default registry. The default is <see langword="null" />.</value>
	public string? IndexServerAddress { get; set; }

	/// <summary>
	/// Gets or sets the version of the runtime.
	/// </summary>
	/// <value>The version of the runtime. The default is <see langword="null" />.</value>
	public string? ServerVersion { get; set; }

	/// <summary>
	/// Gets or sets the kernel version.
	/// </summary>
	/// <value>The kernel version. The default is <see langword="null" />.</value>
	public string? KernelVersion { get; set; }

	/// <summary>
	/// Gets or sets the operating system.
	/// </summary>
	/// <value>The operating system. The default is <see langword="null" />.</value>
	public string? OperatingSystem { get; set; }

	/// <summary>
	/// Gets or sets the total memory in bytes.
	/// </summary>
	/// <value>The total memory in bytes. The default is <see langword="null" />.</value>
	public long? MemTotal { get; set; }

	/// <summary>
	/// Gets or sets the labels of the runtime, each as <c>name=value</c>.
	/// </summary>
	/// <value>The labels of the runtime, each as <c>name=value</c>. The default is <see langword="null" />.</value>
	public IList<string>? Labels { get; set; }
}
