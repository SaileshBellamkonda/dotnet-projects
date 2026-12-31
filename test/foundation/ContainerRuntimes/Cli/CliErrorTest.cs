namespace GoldBull.ContainerRuntimes.Cli;

/// <summary>
/// Covers how the text a command prints for a failure becomes an exception.
/// </summary>
public sealed class CliErrorTest
{
	/// <summary>
	/// Messages of docker, wslc and nerdctl for a resource that does not exist.
	/// </summary>
	/// <param name="resource">The resource the command addressed.</param>
	/// <param name="error">The text the command printed.</param>
	/// <param name="expected">The expected exception type.</param>
	[Theory]
	[InlineData(nameof(CliResource.Container), "Error response from daemon: No such container: abc", typeof(GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException))]
	[InlineData(nameof(CliResource.Container), "Error: No such object: abc", typeof(GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException))]
	[InlineData(nameof(CliResource.Container), "Object not found: abc", typeof(GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException))]
	[InlineData(nameof(CliResource.Container), "Container 'abc' not found.\nError code: WSLC_E_CONTAINER_NOT_FOUND", typeof(GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException))]
	[InlineData(nameof(CliResource.Container), "1 errors: no such container abc", typeof(GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException))]
	[InlineData(nameof(CliResource.Container), "Error response from daemon: No such image: alpine:3", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Image), "Error: No such object: alpine:3", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Image), "Image 'alpine:3' not found.", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Container), "level=fatal msg=\"image not available: \\\"alpine:3\\\"\"", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Image), "Error response from daemon: manifest for alpine:none not found: manifest unknown", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Image), "Error response from daemon: pull access denied for x, repository does not exist or may require 'docker login'", typeof(GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException))]
	[InlineData(nameof(CliResource.Network), "Error response from daemon: network abc not found", typeof(GoldBull.ContainerRuntimes.Models.DockerNetworkNotFoundException))]
	[InlineData(nameof(CliResource.Network), "Network not found: 'abc'", typeof(GoldBull.ContainerRuntimes.Models.DockerNetworkNotFoundException))]
	[InlineData(nameof(CliResource.Container), "failed to set up container networking: network abc not found", typeof(GoldBull.ContainerRuntimes.Models.DockerNetworkNotFoundException))]
	[InlineData(nameof(CliResource.Volume), "Error response from daemon: get abc: no such volume", typeof(GoldBull.ContainerRuntimes.Models.DockerApiException))]
	public void MissingResourceIsRecognized(string resource, string error, Type expected)
	{
		GoldBull.ContainerRuntimes.Models.DockerApiException exception = CliError.ToException(Enum.Parse<CliResource>(resource), Failure(error));

		Assert.IsType(expected, exception);
		Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
	}

	/// <summary>
	/// The status decides whether a call is retried, so it follows from what the command printed.
	/// </summary>
	/// <param name="error">The text the command printed.</param>
	/// <param name="expected">The expected status code.</param>
	[Theory]
	[InlineData("Error response from daemon: removal of container abc is already in progress", HttpStatusCode.Conflict)]
	[InlineData("Error response from daemon: Conflict. The container name \"/x\" is already in use", HttpStatusCode.Conflict)]
	[InlineData("Error response from daemon: unauthorized: incorrect username or password", HttpStatusCode.Unauthorized)]
	[InlineData("permission denied while trying to connect to the Docker daemon socket", HttpStatusCode.Forbidden)]
	[InlineData("toomanyrequests: You have reached your pull rate limit.", HttpStatusCode.TooManyRequests)]
	[InlineData("Cannot connect to the Docker daemon at unix:///var/run/docker.sock. Is the docker daemon running?", HttpStatusCode.ServiceUnavailable)]
	[InlineData("net/http: TLS handshake timeout", HttpStatusCode.RequestTimeout)]
	[InlineData("received unexpected HTTP status: 502 Bad Gateway", HttpStatusCode.InternalServerError)]
	[InlineData("read: connection reset by peer", HttpStatusCode.InternalServerError)]
	[InlineData("unknown flag: --nope", HttpStatusCode.BadRequest)]
	[InlineData("exec: \"nope\": executable file not found in $PATH", HttpStatusCode.BadRequest)]
	public void StatusFollowsFromTheMessage(string error, HttpStatusCode expected)
	{
		GoldBull.ContainerRuntimes.Models.DockerApiException exception = CliError.ToException(CliResource.Container, Failure(error));

		Assert.Equal(expected, exception.StatusCode);
		Assert.Equal(error, exception.ResponseBody);
	}

	/// <summary>
	/// A command that printed nothing to its error stream is described by its output, or else by its exit code.
	/// </summary>
	[Fact]
	public void EmptyErrorFallsBackToOutputAndExitCode()
	{
		Assert.Equal("on stdout", CliError.ToException(CliResource.Container, new CliResult(1, "on stdout\n"u8.ToArray(), default)).ResponseBody);
		Assert.Equal("The command exited with code 125.", CliError.ToException(CliResource.Container, new CliResult(125, default, default)).ResponseBody);
	}

	/// <summary>
	/// A successful result passes through.
	/// </summary>
	[Fact]
	public void SuccessDoesNotThrow()
	{
		CliResult result = new(0, default, default);

		Assert.Equal(result, result.EnsureSuccess(CliResource.Container));
		Assert.Throws<GoldBull.ContainerRuntimes.Models.DockerApiException>(() => Failure("boom").EnsureSuccess(CliResource.Container));
	}

	/// <summary>
	/// The user of a URL in the command's message does not reach the exception.
	/// </summary>
	[Fact]
	public void UrlUserIsNotRepeated()
	{
		DockerApiException exception = CliError.ToException(CliResource.Container, Failure("error during connect: Get \"tcp://admin:hunter2@engine:2376/v1\": no route"));

		Assert.DoesNotContain("admin", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.Message, StringComparison.Ordinal);
		Assert.Contains("tcp://engine:2376/v1", exception.ResponseBody, StringComparison.Ordinal);
	}

	private static CliResult Failure(string error) => new(1, default, Encoding.UTF8.GetBytes(error + "\n"));
}
