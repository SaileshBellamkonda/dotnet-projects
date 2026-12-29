using GoldBull.Berth.Tests.Networking;

namespace GoldBull.Berth.Tests.Compose;

/// <summary>
/// One compose file with a Linux database and a Windows service that depends on it: the service reaches the database once,
/// when it starts, the database container reaches the service, and the test reaches both.
/// </summary>
/// <remarks>
/// Explicit, because it needs a Windows host with both engines and adds a firewall rule. The Berth workflow runs it.
/// </remarks>
public sealed class MixedComposeTest
{
	// PostgreSQL License, the image of the tests of the PostgreSql module.
	private const string DATABASE_IMAGE = "postgres:15.17-alpine@sha256:09e4f20b14ddb3dfe3a0c825b206032aaf8f28300ba2070c0b60fc1c10c6abc7";

	private const string DATABASE = "db";

	private const ushort DATABASE_PORT = 5432;

	private const string APPLICATION = "app";

	private const ushort APPLICATION_PORT = 80;

	// One connection and no second try: the database has to answer by its name when the service starts. It sends the
	// request for encryption of PostgreSQL, which a server without it answers with 'N' (78). A TCP connection alone would
	// not tell, as a stand-in accepts one whether or not it reaches the database.
	private const string CONNECT_ONCE = """
		try {
			$database = New-Object System.Net.Sockets.TcpClient('db', 5432)
			$stream = $database.GetStream()
			$stream.ReadTimeout = 30000
			$stream.Write([byte[]](0, 0, 0, 8, 4, 210, 22, 47), 0, 8)
			Write-Output "database-answer=$($stream.ReadByte())"
			$database.Close()
		} catch {
			Write-Output "database-unreachable: $_"
		}
		""";

	private readonly CrossEngineFixture _fixture = new();

	/// <summary>
	/// The project works with its database on <c>wslc</c>.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public Task ALinuxDatabaseAndAWindowsServiceWorkTogetherOnWslc() => WorkTogetherAsync(WslcRuntime.RUNTIME_NAME);

	/// <summary>
	/// The project works with its database on <c>wsl</c>.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public Task ALinuxDatabaseAndAWindowsServiceWorkTogetherOnWsl() => WorkTogetherAsync(WslRuntime.RUNTIME_NAME);

	// The same image as the Windows stand-in, so that the run pulls only one Windows image.
	private static string ProjectFile()
	{
		string windowsImage = StandInCommands.WindowsImage(WindowsHostImage.TagFor(Environment.OSVersion.Version));
		string script = Convert.ToBase64String(Encoding.Unicode.GetBytes(CrossEngineFixture.WindowsService(CONNECT_ONCE)));

		// YAML takes spaces, and this repository indents with tabs.
		return $"""
			services:
				{DATABASE}:
					image: "{DATABASE_IMAGE}"
					environment:
						POSTGRES_PASSWORD: postgres
					ports:
						- "{DATABASE_PORT}"
					healthcheck:
						test: ["CMD", "pg_isready", "-U", "postgres", "-h", "127.0.0.1"]
						interval: 2s
						timeout: 5s
						retries: 30
				{APPLICATION}:
					image: "{windowsImage}"
					platform: windows/amd64
					entrypoint: ["powershell.exe", "-NoProfile", "-NonInteractive", "-EncodedCommand"]
					command: ["{script}"]
					ports:
						- "{APPLICATION_PORT}"
					depends_on:
						{DATABASE}:
							condition: service_healthy
			""".Replace("\t", "  ", StringComparison.Ordinal);
	}

	private static async Task AssertDatabaseAnswersAsync(string host, ushort port, CancellationToken cancellationToken)
	{
		using TcpClient client = new();
		await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(true);
		NetworkStream stream = client.GetStream();

		await stream.WriteAsync(new byte[] { 0, 0, 0, 8, 4, 210, 22, 47 }, cancellationToken).ConfigureAwait(true);
		byte[] answer = new byte[1];
		await stream.ReadExactlyAsync(answer, cancellationToken).ConfigureAwait(true);

		Assert.Equal((byte)'N', answer[0]);
	}

	private async Task WorkTogetherAsync(string linux)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Both engines are those of a Windows host.");

		// Ends the test while it can still tell what it saw. The Windows image is there when the network test ran before.
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(7));
		CancellationToken token = limit.Token;

		string folder = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("N"))).FullName;
		string file = Path.Combine(folder, "compose.yml");
		await File.WriteAllTextAsync(file, ProjectFile(), token).ConfigureAwait(true);

		ComposeContainer compose = new ComposeBuilder()
			.WithRuntime(linux)
			.WithComposeFile(file)
			.WithExposedService(DATABASE, DATABASE_PORT)
			.WithExposedService(APPLICATION, APPLICATION_PORT, Wait.ForWindowsContainer().UntilMessageIsLogged(CrossEngineFixture.WINDOWS_READY))
			.Build();

		await using ConfiguredAsyncDisposable disposal = compose.ConfigureAwait(true);

		// The network that the file does not name.
		string networkName = compose.ProjectName + "_default";

		try
		{
			await compose.StartAsync(token).ConfigureAwait(true);
			_fixture.Note($"The project runs, its database on {linux}.");

			IContainer database = compose.GetServiceContainer(DATABASE);
			IContainer application = compose.GetServiceContainer(APPLICATION);

			await AssertRunsOnAsync(linux, compose.ProjectName, database.Id, token).ConfigureAwait(true);

			(string log, string errors) = await application.GetLogsAsync(ct: token).ConfigureAwait(true);
			_fixture.Note($"The Windows service logged: {log.Trim()} {errors.Trim()}");
			Assert.Contains("database-answer=78", log, StringComparison.Ordinal);

			await _fixture.AssertReachesAsync(database, "Linux -> Windows", ["wget", "-q", "-O", "-", "-T", "20", "http://app:80/"], CrossEngineFixture.WINDOWS_GREETING, token).ConfigureAwait(true);

			await AssertDatabaseAnswersAsync(compose.GetServiceHost(DATABASE, DATABASE_PORT), compose.GetServicePort(DATABASE, DATABASE_PORT), token).ConfigureAwait(true);
			_fixture.Note("Host -> database: answered.");

			using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(20) };
			Uri address = new($"http://{compose.GetServiceHost(APPLICATION, APPLICATION_PORT)}:{compose.GetServicePort(APPLICATION, APPLICATION_PORT)}/");
			Assert.Equal(CrossEngineFixture.WINDOWS_GREETING, await client.GetStringAsync(address, token).ConfigureAwait(true));
			_fixture.Note("Host -> Windows service: answered.");

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_fixture.Note($"Failed: {exception}");

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => compose.GetServiceContainer(APPLICATION), "cmd", "/c", "ipconfig /all & nslookup db").ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => compose.GetServiceContainer(DATABASE), "sh", "-c", "cat /etc/resolv.conf /etc/hosts; getent hosts app host.wslc.internal").ConfigureAwait(true);

			throw;
		}
	}

	// The leg would prove nothing about its runtime if the project had moved the database to another one.
	private static async Task AssertRunsOnAsync(string linux, string project, string id, CancellationToken cancellationToken)
	{
		CleanupEngine engine = RuntimeProvider.Get(linux).GetCleanupEngine()!;
		string[] list = [engine.ContainerListVerb, "--quiet", "--no-trunc", "--filter", $"label={ComposeContainer.COMPOSE_PROJECT_LABEL}={project}"];

		CliResult result = await new CliRunner()
			.CaptureAsync(new CliCommand(engine.FileName, [.. engine.Arguments, .. list]) { Environment = engine.Environment }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Contains(id, result.OutputText, StringComparison.Ordinal);
	}
}
