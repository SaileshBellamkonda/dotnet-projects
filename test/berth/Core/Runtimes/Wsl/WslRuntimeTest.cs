#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Wsl;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Wsl;

/// <summary>
/// Covers how the commands of the docker runtime reach the client in the distribution, with a stand-in for
/// <c>wsl.exe</c>.
/// </summary>
public sealed class WslRuntimeTest : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("berth-wsl-test-");

	private readonly Wsl _wsl = new();

	/// <inheritdoc />
	public void Dispose() => _folder.Delete(recursive: true);

	/// <summary>
	/// A path on a drive is found under <c>/mnt</c>; a path of the distribution stays.
	/// </summary>
	/// <param name="hostPath">The path that is given.</param>
	/// <param name="expected">The path inside the distribution.</param>
	[Theory]
	[InlineData(@"D:\work\a file.env", "/mnt/d/work/a file.env")]
	[InlineData("d:/data/", "/mnt/d/data/")]
	[InlineData(@"E:\", "/mnt/e/")]
	[InlineData("/var/run/docker.sock", "/var/run/docker.sock")]
	public void PathsAreTranslated(string hostPath, string expected)
	{
		WslRuntime runtime = Runtime();

		Assert.Equal(expected, runtime.ToRuntimePath(hostPath));
		Assert.Equal(expected, runtime.ToBindSource(hostPath));
	}

	/// <summary>
	/// A share or a relative path is not reachable in the distribution.
	/// </summary>
	/// <param name="hostPath">The path that is given.</param>
	[Theory]
	[InlineData(@"\\server\share\file")]
	[InlineData("relative/file")]
	[InlineData("C:file")]
	public void OtherPathsAreRejected(string hostPath)
		=> Assert.Throws<RuntimeSettingNotSupportedException>(() => Runtime().ToRuntimePath(hostPath));

	/// <summary>
	/// Docker Compose resolves relative bind sources against its own paths, so they have to be those of the engine.
	/// </summary>
	[Fact]
	public void ComposeSeesFilesWhereTheEngineSeesThem()
		=> Assert.Equal("/mnt/d/work/app", ComposeBuilder.GetEnginePath(@"D:\work\app", Runtime()));

	/// <summary>
	/// The engine is reached over its socket only.
	/// </summary>
	[Fact]
	public void EndpointIsTheSocketOfTheDistribution()
		=> Assert.Equal("unix:///var/run/docker.sock", Runtime().EngineEndpoint?.ToString());

	/// <summary>
	/// The test helpers ask the engine of the distribution by its name, which is the one the library gives it.
	/// </summary>
	[Fact]
	public void TestHelpersNameTheDistributionOfTheLibrary()
		=> Assert.Equal(DockerCli.WslDistributionName, WslDistributionOptions.CreateDefault().Name);

	/// <summary>
	/// A command of the docker runtime follows <c>--exec</c> argument by argument, without a shell.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CommandsRunWithTheClientOfTheDistribution()
	{
		await Runtime().Volumes.DeleteAsync("a; b $c", TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(_wsl.Client);
		Assert.Equal("wsl.exe", command.FileName);
		Assert.Equal(["--distribution", "berth-test", "--user", "root", "--exec", "/usr/bin/docker", "volume", "rm", "a; b $c"], command.Arguments);
		Assert.Equal(string.Empty, command.Environment!["WSLENV"]);
	}

	/// <summary>
	/// A value that cannot go into the env file travels as a variable that WSL forwards, not as an argument.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task VariablesAreForwardedAndNotArguments()
	{
		Models.CreateContainerParameters parameters = new() { Image = "alpine", Env = ["KEY=first\nsecret"] };

		_ = await Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(_wsl.Client);
		Assert.Equal("first\nsecret", command.Environment!["KEY"]);
		Assert.Equal("KEY/u", command.Environment["WSLENV"]);
		Assert.DoesNotContain(command.Arguments, argument => argument.Contains("secret", StringComparison.Ordinal));
	}

	/// <summary>
	/// A name that the list of forwarded variables cannot hold is refused before anything runs.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NameThatCannotBeForwardedIsRefused()
	{
		Models.CreateContainerParameters parameters = new() { Image = "alpine", Env = ["A:B=first\nsecond"] };

		await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken));

		Assert.Empty(_wsl.Client);
	}

	/// <summary>
	/// A command that fails in ordinary use does not make the next one look for Docker again.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task OrdinaryFailureDoesNotCheckTheEngineAgain()
	{
		WslRuntime runtime = Runtime();
		_wsl.ClientExitCode = 1;
		_wsl.ClientError = "Error response from daemon: No such volume: a";

		await Assert.ThrowsAnyAsync<Exception>(() => runtime.Volumes.DeleteAsync("a", TestContext.Current.CancellationToken));
		await Assert.ThrowsAnyAsync<Exception>(() => runtime.Volumes.DeleteAsync("a", TestContext.Current.CancellationToken));

		Assert.Equal(1, _wsl.Checks);
	}

	/// <summary>
	/// Docker is asked for again only after a command could not reach it.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EngineIsCheckedAgainAfterAFailure()
	{
		WslRuntime runtime = Runtime();

		await runtime.Volumes.DeleteAsync("a", TestContext.Current.CancellationToken);
		await runtime.Volumes.DeleteAsync("b", TestContext.Current.CancellationToken);
		Assert.Equal(1, _wsl.Checks);

		_wsl.ClientExitCode = 1;
		_wsl.ClientError = "Cannot connect to the Docker daemon at unix:///var/run/docker.sock. Is the docker daemon running?";
		await Assert.ThrowsAnyAsync<Exception>(() => runtime.Volumes.DeleteAsync("c", TestContext.Current.CancellationToken));
		_wsl.ClientExitCode = 0;
		await runtime.Volumes.DeleteAsync("d", TestContext.Current.CancellationToken);

		Assert.Equal(2, _wsl.Checks);
	}

	private WslRuntime Runtime()
	{
		WslArtifact rootfs = new(new Uri("https://publisher.invalid/rootfs.tar.gz"), "unused");
		WslDistributionOptions options = new(_folder.FullName, "berth-test", rootfs);

		return new WslRuntime(_wsl, new WslDistribution(_wsl, options));
	}

	/// <summary>
	/// A ready distribution whose Docker answers. It keeps the commands of the runtime apart from those that look after
	/// the distribution.
	/// </summary>
	private sealed class Wsl : ICliRunner
	{
		private readonly TaskCompletionSource<int> _held = new();

		public List<CliCommand> Client { get; } = [];

		public int Checks { get; private set; }

		public int ClientExitCode { get; set; }

		public string ClientError { get; set; } = string.Empty;

		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			string line = string.Join(' ', command.Arguments);
			string output = string.Empty;
			int exitCode = 0;

			if (line.Contains("/bin/sleep", StringComparison.Ordinal))
			{
				return await _held.Task.ConfigureAwait(false);
			}

			if (line == "--list --quiet")
			{
				output = "berth-test\n";
			}
			else if (line.EndsWith("docker version", StringComparison.Ordinal) && !command.Arguments.Contains("/usr/bin/docker"))
			{
				Checks++;
			}
			else if (command.Arguments.Contains("/usr/bin/docker"))
			{
				Client.Add(command);
				exitCode = ClientExitCode;

				if (exitCode != 0)
				{
					await standardError.WriteAsync(Encoding.UTF8.GetBytes(ClientError), cancellationToken)
						.ConfigureAwait(false);
				}

				output = "0123456789abcdef\n";
			}

			await standardOutput.WriteAsync(Encoding.UTF8.GetBytes(output), cancellationToken)
				.ConfigureAwait(false);

			return exitCode;
		}
	}
}
