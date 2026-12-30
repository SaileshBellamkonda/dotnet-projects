namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Covers the image, network and volume commands without an engine. Command forms and error texts are those the sources of
/// <c>wslc</c> 3.0.5 define.
/// </summary>
public sealed class WslcResourceCommandsTest
{
	private static readonly Models.AuthConfig _credential = new() { ServerAddress = "registry.invalid", Username = "user", Password = "hunter2" };

	/// <summary>
	/// Images, networks and volumes are listed and inspected by their type.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ResourcesAreListedAndInspectedByType()
	{
		FakeCliRunner runner = new(
			FakeCliRunner.Success("sha256:1\r\n"), FakeCliRunner.Success(Recorded.Text("image-inspect.json")),
			FakeCliRunner.Success("n\r\n"), FakeCliRunner.Success(Recorded.Text("network-inspect.json")),
			FakeCliRunner.Success("v\r\n"), FakeCliRunner.Success(Recorded.Text("volume-inspect.json")));
		WslcRuntime runtime = new(runner);

		ImagesListResponse image = Assert.Single(await runtime.Images.ListAsync(null, TestContext.Current.CancellationToken));
		NetworkResponse network = Assert.Single(await runtime.Networks.ListAsync(null, TestContext.Current.CancellationToken));
		VolumeResponse volume = Assert.Single(await runtime.Volumes.ListAsync(null, TestContext.Current.CancellationToken));

		Assert.Equal(["mirror.gcr.io/library/alpine:3.22"], image.RepoTags);
		Assert.Equal("nf-yes", network.Name);
		Assert.Equal("vf-yes", volume.Name);
		Assert.Equal(
			[
				"image ls --no-trunc --quiet", "inspect --type image sha256:1",
				"network ls --no-trunc --quiet", "inspect --type network n",
				"volume ls --quiet", "inspect --type volume v",
			],
			Commands(runner));
	}

	/// <summary>
	/// A resource that does not exist is reported as such.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingResourcesAreNotFound()
	{
		CliResult missing = FakeCliRunner.Failure(Recorded.Text("missing-inspect.stderr.txt"));
		FakeCliRunner runner = new(missing, missing, missing, FakeCliRunner.Failure("Volume not found: 'v'\r\nError code: WSLC_E_VOLUME_NOT_FOUND\r\n"), FakeCliRunner.Failure("Volume 'v' is in use.\r\nError code: ERROR_SHARING_VIOLATION\r\n"));
		WslcRuntime runtime = new(runner);

		await Assert.ThrowsAsync<Models.DockerImageNotFoundException>(() => runtime.Images.InspectAsync("x", TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<Models.DockerNetworkNotFoundException>(() => runtime.Networks.InspectAsync("x", TestContext.Current.CancellationToken));
		DockerApiException volume = await Assert.ThrowsAsync<Models.DockerApiException>(() => runtime.Volumes.InspectAsync("x", TestContext.Current.CancellationToken));
		DockerApiException removal = await Assert.ThrowsAsync<Models.DockerApiException>(() => runtime.Volumes.DeleteAsync("v", TestContext.Current.CancellationToken));
		DockerApiException busy = await Assert.ThrowsAsync<Models.DockerApiException>(() => runtime.Volumes.DeleteAsync("v", TestContext.Current.CancellationToken));

		Assert.Equal(HttpStatusCode.NotFound, volume.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, removal.StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
	}

	/// <summary>
	/// Creating, connecting and removing name what they work on.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworksAndVolumesBuildTheirArguments()
	{
		FakeCliRunner runner = new([.. Enumerable.Repeat(FakeCliRunner.Success("n\r\n"), 6)]);
		WslcRuntime runtime = new(runner);
		Models.NetworksCreateParameters network = new() { Name = "n", Driver = "bridge", Options = new Dictionary<string, string> { ["o"] = "1" } };
		network.Labels["k"] = "v";
		Models.VolumesCreateParameters volume = new() { Name = "v" };
		volume.Labels["k"] = "v";

		Assert.Equal("n", await runtime.Networks.CreateAsync(network, TestContext.Current.CancellationToken));
		await runtime.Networks.ConnectAsync("n", "c", TestContext.Current.CancellationToken);
		await runtime.Networks.DeleteAsync("n", TestContext.Current.CancellationToken);
		await runtime.Volumes.CreateAsync(volume, TestContext.Current.CancellationToken);
		await runtime.Volumes.DeleteAsync("v", TestContext.Current.CancellationToken);
		await runtime.Images.DeleteAsync("i", TestContext.Current.CancellationToken);

		Assert.Equal(
			[
				"network create --driver bridge --opt o=1 --label k=v n", "network connect n c", "network rm n",
				"volume create --label k=v v", "volume rm v", "image rm --force i",
			],
			Commands(runner));
	}

	/// <summary>
	/// A refused pull says how to log in, and neither logs in nor out itself.
	/// </summary>
	/// <param name="image">The pulled image.</param>
	/// <param name="login">The command the message names.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("registry.invalid/team/i:1", "'wslc login registry.invalid'")]
	[InlineData("localhost:5000/i", "'wslc login localhost:5000'")]
	[InlineData("team/i", "'wslc login'")]
	[InlineData("i", "'wslc login'")]
	public async Task RefusedPullSaysToLogIn(string image, string login)
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("unauthorized: authentication required\r\nError code: E_FAIL\r\n"));
		IRuntimeImageOperations images = new WslcRuntime(runner).Images;

		DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => images.PullAsync(new Models.ImagesCreateParameters { FromImage = image }, _credential, null, TestContext.Current.CancellationToken));

		Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
		Assert.Contains("authentication required", exception.Message, StringComparison.Ordinal);
		Assert.Contains(login, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.ToString(), StringComparison.Ordinal);
		Assert.Equal(["pull " + image], Commands(runner));
		Assert.Empty(runner.Inputs);
	}

	/// <summary>
	/// A refusal that reads as a missing repository keeps its type.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RefusedPullKeepsTheTypeOfTheFailure()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("pull access denied for i, repository does not exist or may require 'docker login'"));
		IRuntimeImageOperations images = new WslcRuntime(runner).Images;

		DockerImageNotFoundException exception = await Assert.ThrowsAsync<Models.DockerImageNotFoundException>(() => images.PullAsync(new Models.ImagesCreateParameters { FromImage = "i" }, null, null, TestContext.Current.CancellationToken));

		Assert.Contains("'wslc login'", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// The refusal of a registry that answers with "denied" alone says how to log in.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task DeniedPullSaysToLogIn()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure("Head \"https://ghcr.io/v2/team/i/manifests/latest\": denied\r\nError code: E_FAIL\r\n"));
		IRuntimeImageOperations images = new WslcRuntime(runner).Images;

		DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => images.PullAsync(new Models.ImagesCreateParameters { FromImage = "ghcr.io/team/i:latest" }, null, null, TestContext.Current.CancellationToken));

		Assert.Contains("'wslc login ghcr.io'", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// An image without a creation time, which <c>wslc</c> gives as an empty text, can be inspected.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ImageWithoutACreationTimeIsInspected()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("[{\"Id\":\"sha256:1\",\"Created\":\"\",\"Os\":\"linux\"}]"));

		ImageInspectResponse image = await new WslcRuntime(runner).Images.InspectAsync("i", TestContext.Current.CancellationToken);

		Assert.Null(image.Created);
		Assert.Equal("sha256:1", image.ID);
	}

	/// <summary>
	/// The error of a failed build ends with the step that failed, not with the closing lines of <c>wslc</c>.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FailedBuildEndsWithTheFailedStep()
	{
		FakeCliRunner runner = new(FakeCliRunner.Failure(
			"ERROR: process \"x\" did not complete successfully: exit code: 127\r\n" +
			"Error code: E_FAIL\r\n" +
			"If this error was unexpected, please consider searching for existing issues or filing a new issue at https://github.com/microsoft/WSL/issues.\r\n"));
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			ImageBuildRequest request = new(new Models.ImageBuildParameters(), context);

			DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => new WslcRuntime(runner).Images.BuildAsync(request, null, TestContext.Current.CancellationToken));

			Assert.EndsWith("exit code: 127", exception.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Another platform cannot be pulled.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PullRejectsAPlatform()
	{
		FakeCliRunner runner = new();
		IRuntimeImageOperations images = new WslcRuntime(runner).Images;

		RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => images.PullAsync(new Models.ImagesCreateParameters { FromImage = "i", Platform = "linux/arm64" }, null, null, TestContext.Current.CancellationToken));

		Assert.True(exception.Setting.SupportedByAnotherRuntime);
		Assert.Empty(runner.Commands);
	}

	/// <summary>
	/// A build passes the context on the standard input and reports the progress lines.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuildBuildsTheArguments()
	{
		FakeCliRunner runner = new(new CliResult(0, default, Encoding.UTF8.GetBytes("step\n")));
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			Models.ImageBuildParameters parameters = new()
			{
				Dockerfile = "Dockerfile",
				Target = "t",
				NoCache = true,
				Pull = "true",
				Tags = ["i:1"],
				BuildArgs = new Dictionary<string, string> { ["A"] = "1" },
				Labels = new Dictionary<string, string> { ["k"] = "v" },
			};
			List<string?> lines = [];

			await new WslcRuntime(runner).Images.BuildAsync(new ImageBuildRequest(parameters, context), new SynchronousProgress(message => lines.Add(message.Stream)), TestContext.Current.CancellationToken);

			Assert.Equal(["build --progress plain --file Dockerfile --target t --no-cache --pull --tag i:1 --build-arg A=1 --label k=v -"], Commands(runner));
			Assert.Same(context, runner.Commands[0].StandardInput);
			Assert.Equal(["step"], lines);
		}
	}

	/// <summary>
	/// A secret goes to the command in a file, which is removed after the build.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuildPassesSecretsInFiles()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			Mock<IResourceMapping> secret = new();
			secret.Setup(mapping => mapping.GetAllBytesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Encoding.UTF8.GetBytes("hunter2"));
			ImageBuildRequest request = new(new Models.ImageBuildParameters(), context) { Secrets = new Dictionary<string, IResourceMapping> { ["key"] = secret.Object } };

			await new WslcRuntime(runner).Images.BuildAsync(request, null, TestContext.Current.CancellationToken);

			IReadOnlyList<string> arguments = Assert.Single(runner.Commands).Arguments;
			string source = arguments[4];
			Assert.Equal(["build", "--progress", "plain", "--secret", source, "-"], arguments);
			Assert.StartsWith("id=key,src=", source, StringComparison.Ordinal);
			Assert.Equal("hunter2", Assert.Single(runner.Secrets));
			Assert.False(File.Exists(source["id=key,src=".Length..]));
		}
	}

	/// <summary>
	/// A build setting the command lacks fails the build before a command starts.
	/// </summary>
	/// <param name="setting">The name of the setting.</param>
	/// <param name="elsewhere">Whether another runtime has it.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("Platform", true)]
	[InlineData("NetworkMode", true)]
	[InlineData("ShmSize", true)]
	[InlineData("ExtraHosts", true)]
	[InlineData("CacheFrom", true)]
	[InlineData("Ssh", true)]
	[InlineData("Memory", false)]
	[InlineData("Squash", false)]
	[InlineData("BuildArgs[A]", false)]
	public async Task BuildRejectsWhatTheCommandLacks(string setting, bool elsewhere)
	{
		FakeCliRunner runner = new();
		IRuntimeImageOperations images = new WslcRuntime(runner).Images;
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			Models.ImageBuildParameters parameters = new();
			ImageBuildRequest request = new(parameters, context);

			switch (setting)
			{
				case "Platform":
					parameters.Platform = "linux/arm64";
					break;
				case "NetworkMode":
					parameters.NetworkMode = "host";
					break;
				case "ShmSize":
					parameters.ShmSize = 1;
					break;
				case "ExtraHosts":
					parameters.ExtraHosts = ["a:1.2.3.4"];
					break;
				case "CacheFrom":
					parameters.CacheFrom = ["c"];
					break;
				case "Ssh":
					request = request with { Ssh = new Dictionary<string, IEnumerable<string>> { ["default"] = [] } };
					break;
				case "Memory":
					parameters.Memory = 1;
					break;
				case "Squash":
					parameters.Squash = true;
					break;
				default:
					parameters.BuildArgs = new Dictionary<string, string> { ["A=B"] = "1" };
					break;
			}

			RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => images.BuildAsync(request, null, TestContext.Current.CancellationToken));

			Assert.Equal(new SettingRejection("ImageBuildParameters." + setting, elsewhere), exception.Setting);
			Assert.Empty(runner.Commands);
		}
	}

	private static string[] Commands(FakeCliRunner runner)
		=> [.. runner.Commands.Select(static command => string.Join(' ', command.Arguments))];

	private sealed class SynchronousProgress(Action<Models.JSONMessage> report) : IProgress<Models.JSONMessage>
	{
		public void Report(Models.JSONMessage value) => report(value);
	}
}
