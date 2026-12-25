#nullable enable

using System.Collections.Generic;
using System.IO;

using GoldBull.Berth.Configurations;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Describes an image build.
/// </summary>
/// <param name="Parameters">The settings of the build. The Dockerfile path is relative to the build context.</param>
/// <param name="Context">The build context as a tar archive.</param>
internal sealed record ImageBuildRequest(Models.ImageBuildParameters Parameters, Stream Context)
{
	/// <summary>
	/// Gets the secrets the build can mount.
	/// </summary>
	/// <value>The content by secret ID. The default is <see langword="null" />.</value>
	public IReadOnlyDictionary<string, IResourceMapping>? Secrets { get; init; }

	/// <summary>
	/// Gets the SSH agents and keys the build can use.
	/// </summary>
	/// <value>The agent socket or key paths by SSH ID. The default is <see langword="null" />.</value>
	public IReadOnlyDictionary<string, IEnumerable<string>>? Ssh { get; init; }
}
