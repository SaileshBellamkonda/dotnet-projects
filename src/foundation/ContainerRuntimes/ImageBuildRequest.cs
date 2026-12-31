namespace GoldBull.ContainerRuntimes;

/// <summary>
/// Describes an image build.
/// </summary>
/// <param name="Parameters">The settings of the build. The Dockerfile path is relative to the build context.</param>
/// <param name="Context">The build context as a tar archive.</param>
public sealed record ImageBuildRequest(Models.ImageBuildParameters Parameters, Stream Context)
{
	/// <summary>
	/// Gets the secrets the build can mount.
	/// </summary>
	/// <value>A function that reads the content, by secret ID. The default is <see langword="null" />.</value>
	public IReadOnlyDictionary<string, Func<CancellationToken, Task<byte[]>>>? Secrets { get; init; }

	/// <summary>
	/// Gets the SSH agents and keys the build can use.
	/// </summary>
	/// <value>The agent socket or key paths by SSH ID. The default is <see langword="null" />.</value>
	public IReadOnlyDictionary<string, IEnumerable<string>>? Ssh { get; init; }
}
