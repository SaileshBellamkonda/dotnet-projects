#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Windows;

/// <summary>
/// Covers finding the Windows engine, the commands sent to it and the image tag of the host, with a stand-in for
/// <c>docker.exe</c>.
/// </summary>
public sealed class WindowsRuntimeTest
{
	private const string Desktop = "npipe:////./pipe/dockerDesktopWindowsEngine";

	private const string Service = "npipe:////./pipe/docker_engine";

	private readonly Docker _docker = new();

	/// <summary>
	/// A configured engine that runs Windows containers is used without naming another.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ConfiguredWindowsEngineIsUsed()
	{
		_docker.Engines[string.Empty] = "windows";

		WindowsRuntime runtime = Runtime();
		await runtime.Volumes.DeleteAsync("a", TestContext.Current.CancellationToken);

		CliCommand command = _docker.Commands[^1];
		Assert.Equal("docker.exe", command.FileName);
		Assert.Equal(["volume", "rm", "a"], command.Arguments);
		Assert.Empty(command.Environment!);
		Assert.Equal(new Uri(Service), runtime.EngineEndpoint);
	}

	/// <summary>
	/// Next to a Linux engine, the pipe of the Windows engine is found and named to every command.
	/// </summary>
	/// <param name="pipe">The pipe on which the Windows engine listens.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(Desktop)]
	[InlineData(Service)]
	public async Task WindowsEngineNextToALinuxOneIsFound(string pipe)
	{
		_docker.Engines[string.Empty] = "linux";
		_docker.Engines[pipe] = "windows";
		WindowsRuntime runtime = Runtime();

		await runtime.Volumes.DeleteAsync("a", TestContext.Current.CancellationToken);
		int asked = _docker.Commands.Count;
		await runtime.Volumes.DeleteAsync("b", TestContext.Current.CancellationToken);

		Assert.Equal(pipe, _docker.Commands[^1].Environment!["DOCKER_HOST"]);
		Assert.Equal(asked + 1, _docker.Commands.Count);
		Assert.Equal(new Uri(pipe), runtime.EngineEndpoint);
		Assert.Equal("127.0.0.1", runtime.GetPublishedPortHost(null));
	}

	/// <summary>
	/// Without a Windows engine the runtime says what it asked and what was answered, and asks again the next time.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NoWindowsEngineFails()
	{
		_docker.Engines[string.Empty] = "linux";
		WindowsRuntime runtime = Runtime();

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.System.GetVersionAsync(TestContext.Current.CancellationToken));

		Assert.Contains("server system 'linux'", exception.Message, StringComparison.Ordinal);
		Assert.Contains(Service, exception.Message, StringComparison.Ordinal);
		Assert.Contains("no answer: open the pipe: not found", exception.Message, StringComparison.Ordinal);
		Assert.Null(runtime.EngineEndpoint);

		_docker.Engines[Service] = "windows";
		Assert.Equal(new Uri(Service), runtime.EngineEndpoint);
	}

	/// <summary>
	/// A missing command is reported as such.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingCommandFails()
	{
		_docker.Missing = true;

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Runtime().System.GetVersionAsync(TestContext.Current.CancellationToken));

		Assert.Contains("docker.exe", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A named pipe is mounted as it is given.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NamedPipeMountReachesTheEngineUnchanged()
	{
		_docker.Engines[string.Empty] = "windows";
		Models.CreateContainerParameters parameters = new()
		{
			Image = "mcr.microsoft.com/windows/nanoserver:ltsc2025",
			HostConfig = new Models.HostConfig
			{
				Mounts = [new Models.Mount { Type = "npipe", Source = @"\\.\pipe\docker_engine", Target = @"\\.\pipe\docker_engine" }],
			},
		};

		_ = await Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		Assert.Contains(_docker.Commands[^1].Arguments, argument => argument.Contains(@"type=npipe,source=\\.\pipe\docker_engine", StringComparison.Ordinal));
	}

	/// <summary>
	/// The image tag follows the build of the host.
	/// </summary>
	/// <param name="build">The build of the host.</param>
	/// <param name="tag">The expected tag.</param>
	[Theory]
	[InlineData(20348, "ltsc2022")]
	[InlineData(22631, "ltsc2022")]
	[InlineData(26100, "ltsc2025")]
	[InlineData(27000, "ltsc2025")]
	public void ImageTagFollowsTheHostBuild(int build, string tag)
		=> Assert.Equal(tag, new WindowsRuntime(_docker, hostVersion: new Version(10, 0, build)).HostImageTag);

	/// <summary>
	/// A host older than the oldest base image is refused.
	/// </summary>
	[Fact]
	public void OlderHostHasNoImageTag()
		=> Assert.Throws<NotSupportedException>(() => new WindowsRuntime(_docker, hostVersion: new Version(10, 0, 17763)).HostImageTag);

	private WindowsRuntime Runtime() => new(_docker, static _ => null);

	/// <summary>
	/// Engines by the value of <c>DOCKER_HOST</c>, the configured one under the empty string.
	/// </summary>
	private sealed class Docker : ICliRunner
	{
		public Dictionary<string, string> Engines { get; } = new(StringComparer.Ordinal);

		public List<CliCommand> Commands { get; } = [];

		public bool Missing { get; set; }

		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			if (Missing)
			{
				throw new Win32Exception();
			}

			Commands.Add(command);

			string host = command.Environment?.GetValueOrDefault("DOCKER_HOST") ?? string.Empty;

			if (!Engines.TryGetValue(host, out string? system))
			{
				await standardError.WriteAsync(Encoding.UTF8.GetBytes("open the pipe:\nnot found\n"), cancellationToken)
					.ConfigureAwait(false);

				return 1;
			}

			string output = command.Arguments[0] switch
			{
				"version" => system,
				"context" => Service,
				_ => "0123456789abcdef",
			};

			await standardOutput.WriteAsync(Encoding.UTF8.GetBytes(output + "\n"), cancellationToken)
				.ConfigureAwait(false);

			return 0;
		}
	}
}
