#nullable enable

using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Networking;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;
using GoldBull.Berth.Runtimes.Wsl;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Testing;
using GoldBull.Berth.Tests.Networking;

using Xunit;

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
	private const string DatabaseImage = "postgres:15.17-alpine@sha256:09e4f20b14ddb3dfe3a0c825b206032aaf8f28300ba2070c0b60fc1c10c6abc7";

	private const string Database = "db";

	private const ushort DatabasePort = 5432;

	private const string Application = "app";

	private const ushort ApplicationPort = 80;

	// One connection and no second try: the database has to answer by its name when the service starts. It sends the
	// request for encryption of PostgreSQL, which a server without it answers with 'N' (78). A TCP connection alone would
	// not tell, as a stand-in accepts one whether or not it reaches the database.
	private const string ConnectOnce = """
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
	public Task ALinuxDatabaseAndAWindowsServiceWorkTogetherOnWslc() => WorkTogetherAsync(WslcRuntime.RuntimeName);

	/// <summary>
	/// The project works with its database on <c>wsl</c>.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public Task ALinuxDatabaseAndAWindowsServiceWorkTogetherOnWsl() => WorkTogetherAsync(WslRuntime.RuntimeName);

	// The same image as the Windows stand-in, so that the run pulls only one Windows image.
	private static string ProjectFile()
	{
		string windowsImage = StandInCommands.WindowsImage(WindowsHostImage.TagFor(Environment.OSVersion.Version));
		string script = Convert.ToBase64String(Encoding.Unicode.GetBytes(CrossEngineFixture.WindowsService(ConnectOnce)));

		// YAML takes spaces, and this repository indents with tabs.
		return $"""
			services:
				{Database}:
					image: "{DatabaseImage}"
					environment:
						POSTGRES_PASSWORD: postgres
					ports:
						- "{DatabasePort}"
					healthcheck:
						test: ["CMD", "pg_isready", "-U", "postgres", "-h", "127.0.0.1"]
						interval: 2s
						timeout: 5s
						retries: 30
				{Application}:
					image: "{windowsImage}"
					platform: windows/amd64
					entrypoint: ["powershell.exe", "-NoProfile", "-NonInteractive", "-EncodedCommand"]
					command: ["{script}"]
					ports:
						- "{ApplicationPort}"
					depends_on:
						{Database}:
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

		// The port of the database is read from its container: a port named to the builder gets a wait of its own, which
		// would take the place of the wait until the database is healthy.
		ComposeContainer compose = new ComposeBuilder()
			.WithRuntime(linux)
			.WithComposeFile(file)
			.WithExposedService(Application, ApplicationPort, Wait.ForWindowsContainer().UntilMessageIsLogged(CrossEngineFixture.WindowsReady))
			.Build();

		await using ConfiguredAsyncDisposable disposal = compose.ConfigureAwait(true);

		// The network that the file does not name.
		string networkName = compose.ProjectName + "_default";

		try
		{
			await compose.StartAsync(token).ConfigureAwait(true);
			_fixture.Note($"The project runs, its database on {linux}.");

			IContainer database = compose.GetServiceContainer(Database);
			IContainer application = compose.GetServiceContainer(Application);

			await AssertRunsOnAsync(linux, compose.ProjectName, database.Id, token).ConfigureAwait(true);

			(string log, string errors) = await application.GetLogsAsync(ct: token).ConfigureAwait(true);
			_fixture.Note($"The Windows service logged: {log.Trim()} {errors.Trim()}");
			Assert.Contains("database-answer=78", log, StringComparison.Ordinal);

			await _fixture.AssertReachesAsync(database, "Linux -> Windows", ["wget", "-q", "-O", "-", "-T", "20", "http://app:80/"], CrossEngineFixture.WindowsGreeting, token).ConfigureAwait(true);

			await AssertDatabaseAnswersAsync(database.Hostname, database.GetMappedPublicPort(DatabasePort), token).ConfigureAwait(true);
			_fixture.Note("Host -> database: answered.");

			using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(20) };
			Uri address = new($"http://{compose.GetServiceHost(Application, ApplicationPort)}:{compose.GetServicePort(Application, ApplicationPort)}/");
			Assert.Equal(CrossEngineFixture.WindowsGreeting, await client.GetStringAsync(address, token).ConfigureAwait(true));
			_fixture.Note("Host -> Windows service: answered.");

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_fixture.Note($"Failed: {exception}");

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => compose.GetServiceContainer(Application), "cmd", "/c", "ipconfig /all & nslookup db").ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => compose.GetServiceContainer(Database), "sh", "-c", "cat /etc/resolv.conf /etc/hosts; getent hosts app host.wslc.internal").ConfigureAwait(true);

			throw;
		}
	}

	// The leg would prove nothing about its runtime if the project had moved the database to another one.
	private static async Task AssertRunsOnAsync(string linux, string project, string id, CancellationToken cancellationToken)
	{
		CleanupEngine engine = RuntimeProvider.Get(linux).GetCleanupEngine()!;
		string[] list = [engine.ContainerListVerb, "--quiet", "--no-trunc", "--filter", $"label={ComposeContainer.ComposeProjectLabel}={project}"];

		CliResult result = await new CliRunner()
			.CaptureAsync(new CliCommand(engine.FileName, [.. engine.Arguments, .. list]) { Environment = engine.Environment }, cancellationToken)
			.ConfigureAwait(true);

		Assert.Contains(id, result.OutputText, StringComparison.Ordinal);
	}
}
