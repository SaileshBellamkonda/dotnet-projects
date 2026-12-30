namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Drives images, networks, volumes and engine facts on a real engine. Each test removes what it creates, also when it
/// fails. Pulled images stay.
/// </summary>
[Trait("Category", "Docker")]
public sealed class DockerEngineIntegrationTest : IAsyncLifetime
{
	private const string IMAGE = "alpine:3.20.0@sha256:77726ef6b57ddf65bb551896826ec38bc3e53f75cdde31354fbffb4f25238ebd";

	private const string REGISTRY_IMAGE = "registry:2.8.3";

	// The bcrypt line for the user "berth" with the password "berth-test-password", for a registry that only this test runs.
	private const string PASSWORD_LINE = "berth:$2y$05$v18X01jAQisKVR9.zHZDFOfsE9nB6n.zKmRR8scyBK0BjpdFVNUFq\n";

	private readonly DockerRuntime _runtime = new(new CliRunner());

	private readonly string _id = Guid.NewGuid().ToString("N");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private string Name => "berth-test-" + _id;

	private Dictionary<string, string> Labels => new() { ["berth.test"] = _id };

	private FilterByProperty Filter => new FilterByProperty().Add("label", "berth.test=" + _id);

	/// <inheritdoc />
	public async ValueTask InitializeAsync() => await _runtime.Images.PullAsync(new() { FromImage = IMAGE }, null, null, Token)
			.ConfigureAwait(false);

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		foreach (ContainerListResponse container in await _runtime.Containers.ListAsync(Filter, CancellationToken.None).ConfigureAwait(false))
		{
			await _runtime.Containers.RemoveAsync(container.ID!, CancellationToken.None)
				.ConfigureAwait(false);
		}

		foreach (NetworkResponse network in await _runtime.Networks.ListAsync(Filter, CancellationToken.None).ConfigureAwait(false))
		{
			await _runtime.Networks.DeleteAsync(network.ID!, CancellationToken.None)
				.ConfigureAwait(false);
		}

		foreach (VolumeResponse volume in await _runtime.Volumes.ListAsync(Filter, CancellationToken.None).ConfigureAwait(false))
		{
			await _runtime.Volumes.DeleteAsync(volume.Name!, CancellationToken.None)
				.ConfigureAwait(false);
		}

		foreach (ImagesListResponse image in await _runtime.Images.ListAsync(Filter, CancellationToken.None).ConfigureAwait(false))
		{
			await _runtime.Images.DeleteAsync(image.ID!, CancellationToken.None)
				.ConfigureAwait(false);
		}
	}

	/// <summary>
	/// A network and a volume are created, found by their label, used by a container and deleted.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworksAndVolumesAreManaged()
	{
		string networkId = await _runtime.Networks.CreateAsync(new() { Name = Name, Driver = "bridge", Labels = Labels }, Token);
		string volume = await _runtime.Volumes.CreateAsync(new() { Name = Name, Labels = Labels }, Token);

		Assert.Equal(networkId, Assert.Single(await _runtime.Networks.ListAsync(Filter, Token)).ID);
		Assert.Equal(Name, (await _runtime.Networks.InspectAsync(networkId, Token)).Name);
		Assert.Equal(volume, Assert.Single(await _runtime.Volumes.ListAsync(Filter, Token)).Name);
		Assert.Equal(_id, (await _runtime.Volumes.InspectAsync(volume, Token)).Labels!["berth.test"]);

		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = new() { Image = IMAGE, Cmd = ["sleep", "600"], Labels = Labels };
		parameters.HostConfig.Mounts = [new() { Type = "volume", Source = volume, Target = "/v" }];
		string container = await _runtime.Containers.CreateAsync(parameters, Token);
		await _runtime.Networks.ConnectAsync(networkId, container, Token);
		await _runtime.Containers.StartAsync(container, Token);

		Assert.Contains(Name, (await _runtime.Containers.InspectAsync(container, Token)).NetworkSettings!.Networks!.Keys);
		GoldBull.ContainerRuntimes.Models.DockerApiException inUse = await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(() => _runtime.Volumes.DeleteAsync(volume, Token));
		Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);

		await _runtime.Containers.RemoveAsync(container, Token);
		await _runtime.Networks.DeleteAsync(networkId, Token);
		await _runtime.Volumes.DeleteAsync(volume, Token);

		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerNetworkNotFoundException>(() => _runtime.Networks.InspectAsync(networkId, Token));
		Assert.Empty(await _runtime.Volumes.ListAsync(Filter, Token));
	}

	/// <summary>
	/// An image is built from a tar context with a secret and without a helper container, found, and deleted.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ImageIsBuiltFoundAndDeleted()
	{
		string reference = Name + ":1";
		Func<CancellationToken, Task<byte[]>> secret = _ => Task.FromResult<byte[]>("hidden"u8.ToArray());
		MemoryStream context = Archive("Dockerfile", $"FROM {IMAGE}\nRUN --mount=type=secret,id=key test \"$(cat /run/secrets/key)\" = hidden\n");
		await using (context.ConfigureAwait(true))
		{
			ImageBuildRequest request = new(new() { Dockerfile = "Dockerfile", Tags = [reference], Labels = Labels }, context)
			{
				Secrets = new Dictionary<string, Func<CancellationToken, Task<byte[]>>> { ["key"] = secret },
			};

			await _runtime.Images.BuildAsync(request, null, Token);

			ImageInspectResponse image = await _runtime.Images.InspectAsync(reference, Token);
			Assert.Equal(_id, image.Config!.Labels!["berth.test"]);
			Assert.Equal(image.ID, Assert.Single(await _runtime.Images.ListAsync(new FilterByProperty().Add("reference", reference), Token)).ID);

			await _runtime.Images.DeleteAsync(reference, Token);
			await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException>(() => _runtime.Images.InspectAsync(reference, Token));

			MemoryStream broken = Archive("Dockerfile", $"FROM {IMAGE}\nRUN exit 7\n");
			await using (broken.ConfigureAwait(true))
			{
				await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(
					() => _runtime.Images.BuildAsync(new(new() { Tags = [reference], Labels = Labels }, broken), null, Token));
			}
		}
	}

	/// <summary>
	/// A private registry refuses a wrong password and accepts the right one, and the configuration of the user stays as it was.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PrivateRegistryTakesTheGivenPassword()
	{
		string userConfiguration = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker", "config.json");
		byte[]? before = File.Exists(userConfiguration) ? await File.ReadAllBytesAsync(userConfiguration, Token) : null;

		await _runtime.Images.PullAsync(new() { FromImage = REGISTRY_IMAGE }, null, null, Token);

		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = new()
		{
			Image = REGISTRY_IMAGE,
			Labels = Labels,
			Env = ["REGISTRY_AUTH=htpasswd", "REGISTRY_AUTH_HTPASSWD_REALM=berth", "REGISTRY_AUTH_HTPASSWD_PATH=/htpasswd"],
		};
		parameters.HostConfig.PortBindings = new Dictionary<string, IList<GoldBull.ContainerRuntimes.Models.PortBinding>> { ["5000/tcp"] = [new()] };

		string container = await _runtime.Containers.CreateAsync(parameters, Token);
		MemoryStream archive = Archive("htpasswd", PASSWORD_LINE);
		await using (archive.ConfigureAwait(true))
		{
			await _runtime.Containers.CopyToAsync(container, "/", archive, Token);
		}

		await _runtime.Containers.StartAsync(container, Token);

		string port = (await _runtime.Containers.InspectAsync(container, Token)).NetworkSettings!.Ports!["5000/tcp"][0].HostPort!;

		// The engine reaches the published port on its own loopback, which it trusts without TLS.
		string registry = "localhost:" + port;
		GoldBull.ContainerRuntimes.Models.ImagesCreateParameters missing = new() { FromImage = registry + "/none:1" };

		GoldBull.ContainerRuntimes.Models.AuthConfig wrong = new() { ServerAddress = registry, Username = "berth", Password = "nope" };
		GoldBull.ContainerRuntimes.Models.DockerApiException refused = await WhenServingAsync(() => _runtime.Images.PullAsync(missing, wrong, null, Token));
		Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

		GoldBull.ContainerRuntimes.Models.AuthConfig right = new() { ServerAddress = registry, Username = "berth", Password = "berth-test-password" };
		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException>(() => _runtime.Images.PullAsync(missing, right, null, Token));

		Assert.Equal(before, File.Exists(userConfiguration) ? await File.ReadAllBytesAsync(userConfiguration, Token) : null);
	}

	/// <summary>
	/// The engine tells its version and facts.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EngineFactsAreReported()
	{
		Assert.False(await _runtime.System.IsWindowsEngineAsync(Token));
		Assert.NotEmpty((await _runtime.System.GetVersionAsync(Token)).APIVersion!);
		Assert.NotEmpty((await _runtime.System.GetInfoAsync(Token)).ServerVersion!);
	}

	// The registry needs a moment; until then a request fails for another reason than the password.
	private static async Task<GoldBull.ContainerRuntimes.Models.DockerApiException> WhenServingAsync(Func<Task> request)
	{
		for (int attempt = 1; ; attempt++)
		{
			GoldBull.ContainerRuntimes.Models.DockerApiException exception = await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(request)
				.ConfigureAwait(false);

			if (exception.StatusCode == HttpStatusCode.Unauthorized || attempt == 20)
			{
				return exception;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(500), Token)
				.ConfigureAwait(false);
		}
	}

	private static MemoryStream Archive(string name, string content)
	{
		MemoryStream archive = new();

		using (TarOutputStream tar = new(archive, Encoding.UTF8) { IsStreamOwner = false })
		{
			byte[] data = Encoding.UTF8.GetBytes(content);
			TarEntry entry = TarEntry.CreateTarEntry(name);
			entry.Size = data.Length;
			tar.PutNextEntry(entry);
			tar.Write(data);
			tar.CloseEntry();
		}

		archive.Position = 0;
		return archive;
	}
}
