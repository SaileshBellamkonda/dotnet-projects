using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Tests.Runtimes.Docker;

/// <summary>
/// Covers an engine that reports an image as present and then cannot create a container from its reference.
/// </summary>
public sealed class ImagePullAfterCreateTest
{
	private const string REFUSAL = "level=fatal msg=\"image not available: \\\"alpine:3\\\"\"";

	/// <summary>
	/// The image is pulled and the container created again.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ImageTheEngineCannotCreateFromIsPulled()
	{
		FakeCliRunner runner = new(
			FakeCliRunner.Success("{\"Id\":\"sha256:1\"}"),
			FakeCliRunner.Failure(REFUSAL),
			// The pull asks the engine for its registry first.
			FakeCliRunner.Success("{}"),
			FakeCliRunner.Success(string.Empty),
			FakeCliRunner.Success("0123456789ab"));

		string id = await RunAsync(runner, PullPolicy.Missing);

		Assert.Equal("0123456789ab", id);
		Assert.Equal(["image", "create", "info", "pull", "create"], runner.Commands.Select(static command => Verb(command.Arguments)));
	}

	/// <summary>
	/// A policy that never pulls keeps the failure.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PolicyThatNeverPullsKeepsTheFailure()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("{\"Id\":\"sha256:1\"}"), FakeCliRunner.Failure(REFUSAL));

		await Assert.ThrowsAsync<DockerImageNotFoundException>(() => RunAsync(runner, PullPolicy.Never));
	}

	private static Task<string> RunAsync(FakeCliRunner runner, Func<ImageInspectResponse?, bool> pullPolicy)
	{
		// With a host set, the pull does not ask the context for the engine.
		BerthClient client = new(new DockerRuntime(runner, static name => name == "DOCKER_HOST" ? "unix:///var/run/docker.sock" : null), NullLogger.Instance);

		// The command line is made from the labels, which a builder always sets.
		ContainerConfiguration configuration = new(
			new ContainerConfiguration(new ResourceConfiguration<CreateContainerParameters>(labels: new Dictionary<string, string>())),
			new ContainerConfiguration(image: new DockerImage("alpine:3"), imagePullPolicy: pullPolicy));

		return client.RunAsync(configuration, TestContext.Current.CancellationToken);
	}

	// The command after the options that come before it.
	private static string Verb(IReadOnlyList<string> arguments)
		=> arguments.First(static argument => argument is "image" or "create" or "info" or "pull");
}
