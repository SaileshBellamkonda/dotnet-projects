// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>What the container step may run and with which limits. No image is allowed until it is listed.</summary>
public sealed class ContainerStepOptions
{
	/// <summary>Gets or sets the address of the container engine.</summary>
	/// <value>
	/// <see langword="null"/>, the default, takes what the Docker client finds. A <c>unix</c> or <c>npipe</c> address, a loopback
	/// address or an <c>https</c> address; plain <c>tcp</c> to another host is refused.
	/// </value>
	public Uri? Endpoint { get; set; }

	/// <summary>Gets the images that may run.</summary>
	/// <value>Empty, the default, refuses every run.</value>
	public IList<ContainerImageOptions> AllowedImages { get; } = [];

	/// <summary>Gets or sets the memory of one container, swap included.</summary>
	/// <value>512 MiB by default.</value>
	public long MemoryLimitBytes { get; set; } = 512L * 1024 * 1024;

	/// <summary>Gets or sets the processor share of one container in billionths of a processor.</summary>
	/// <value>One processor by default.</value>
	public long NanoCpus { get; set; } = 1_000_000_000;

	/// <summary>Gets or sets the number of processes of one container.</summary>
	/// <value>256 by default.</value>
	public long PidsLimit { get; set; } = 256;

	/// <summary>Gets or sets whether containers get the default bridge network.</summary>
	/// <value><see langword="false"/>, the default, gives them no network.</value>
	public bool AllowNetwork { get; set; }

	/// <summary>Gets or sets how long a run may take when the request says nothing.</summary>
	/// <value>10 minutes by default.</value>
	public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets the longest time a request may ask for.</summary>
	/// <value>1 hour by default.</value>
	public TimeSpan MaxTimeout { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets how many characters of the logs are returned, counted from their end.</summary>
	/// <value>65,536 by default.</value>
	public int MaxLogLength { get; set; } = 65_536;
}
