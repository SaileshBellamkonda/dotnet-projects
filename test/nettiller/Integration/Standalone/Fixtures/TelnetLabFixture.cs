// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Class fixture of the Telnet rows: a throwaway container with a real BusyBox <c>telnetd</c> (see <see cref="TelnetLabImage"/>), built once from a Dockerfile and started on first use.
/// </summary>
/// <remarks>
/// <para>
/// It follows the contract of <see cref="SshTargetFixture"/>: nothing starts before a test asks, no Docker engine is a skip, and an engine that answers but cannot build the image (no network for
/// <c>apk</c>), start the container or reach its Telnet port is a failure with the same <c>TESTCONTAINERS_HOST_OVERRIDE</c> hint. Telnet ports are published to Docker-assigned host ports, the only
/// kind that Rancher Desktop forwards to WSL.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class TelnetLabFixture : IAsyncLifetime
{
	private static readonly TimeSpan _buildTimeout = TimeSpan.FromMinutes(3);

	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(30);

	private readonly Lock _sync = new();

	private Task<TelnetLabResolution>? _resolution;

	private IContainer? _container;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs the server asks for it.

	/// <summary>Returns the Telnet server for a test, or ends the test: skipped when no Docker engine answers, failed when the image or the container cannot be built, started or reached.</summary>
	/// <returns>The server.</returns>
	public async Task<TelnetLab> RequireAsync()
	{
		Task<TelnetLabResolution> resolution;
		lock (_sync)
		{
			_resolution ??= Task.Run(StartAsync, CancellationToken.None);
			resolution = _resolution;
		}

		TelnetLabResolution result = await resolution.WaitAsync(TestContext.Current.CancellationToken);
		if (result.Lab is null)
		{
			if (result.IsFailure)
			{
				Assert.Fail(result.Reason);
			}

			Assert.Skip(result.Reason);
		}

		return result.Lab!;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<TelnetLabResolution>? resolution;
		lock (_sync)
		{
			resolution = _resolution;
		}

		if (resolution is null)
		{
			return;
		}

		try
		{
			_ = await resolution.WaitAsync(_disposeTimeout);
		}
		catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
		{
			_ = ex;
		}

		IContainer? container = _container;
		if (container is null)
		{
			return;
		}

		try
		{
			await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex; // Best effort; Ryuk removes the container when the test process ends.
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: no Docker engine is a skip, everything that goes wrong on an engine that answers is a failure with its reason.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container is owned by the fixture and disposed in DisposeAsync, or here when the start fails.")]
	private async Task<TelnetLabResolution> StartAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync();
		if (!engine.IsAvailable)
		{
			return TelnetLabResolution.Skipped(engine.Reason ?? "No Docker engine is reachable.");
		}

		string hint = $"If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment. Building the image needs the network once (apk).";
		IContainer? container = null;
		try
		{
			try
			{
				await BuildImageAsync();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				return TelnetLabResolution.Failed($"The image of the Telnet server could not be built although the Docker engine is reachable ({Describe(ex)}). {hint}");
			}

			string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
			container = new ContainerBuilder(TelnetLabImage.Tag)
				.WithName("nt-it-telnet-" + Guid.NewGuid().ToString("N")[..8])
				.WithLabel("goldbull.nettiller.it", "telnet-lab")
				.WithPortBinding(TelnetLabImage.LOGIN_PORT, true)
				.WithPortBinding(TelnetLabImage.RAW_PORT, true)
				.WithPortBinding(TelnetLabImage.GAPPED_PORT, true)
				.WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("sh", "-c", FormattableString.Invariant($"nc -z 127.0.0.1 {TelnetLabImage.LOGIN_PORT} && nc -z 127.0.0.1 {TelnetLabImage.RAW_PORT} && nc -z 127.0.0.1 {TelnetLabImage.GAPPED_PORT}")))
				.Build();

			try
			{
				using CancellationTokenSource start = new(_startTimeout);
				await container.StartAsync(start.Token);
				ExecResult passwordResult = await container.ExecAsync(["sh", "-c", $"printf '%s\\n' {SshLabScripts.Quote($"{TelnetLabImage.USER}:{password}")} | chpasswd -c sha512"], start.Token);
				if (passwordResult.ExitCode != 0)
				{
					return TelnetLabResolution.Failed($"Setting the password in the Telnet container failed (exit code {passwordResult.ExitCode}): {passwordResult.Stderr}");
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				return TelnetLabResolution.Failed($"The Telnet container could not be started although the Docker engine is reachable ({Describe(ex)}). {hint}");
			}

			TelnetLab lab = new(container, container.Hostname, container.GetMappedPublicPort(TelnetLabImage.LOGIN_PORT), container.GetMappedPublicPort(TelnetLabImage.RAW_PORT), container.GetMappedPublicPort(TelnetLabImage.GAPPED_PORT), TelnetLabImage.USER, password);
			_container = container;
			container = null;
			return TelnetLabResolution.Available(lab);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return TelnetLabResolution.Failed($"Looking for the Telnet server failed unexpectedly: {Describe(ex)}. {hint}");
		}
		finally
		{
			if (container is not null)
			{
				try
				{
					await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout);
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
				}
			}
		}
	}

	private static async Task BuildImageAsync()
	{
		string directory = Directory.CreateTempSubdirectory("nettiller-telnet-image-").FullName;
		try
		{
			await File.WriteAllTextAsync(Path.Combine(directory, "Dockerfile"), TelnetLabImage.Dockerfile);
			await File.WriteAllTextAsync(Path.Combine(directory, TelnetLabImage.LOGIN_FILE), TelnetLabImage.LoginScript);
			IFutureDockerImage image = new ImageFromDockerfileBuilder()
				.WithName(TelnetLabImage.Tag)
				.WithDockerfileDirectory(directory)
				.WithDockerfile("Dockerfile")
				.WithDeleteIfExists(false)
				.WithCleanUp(false)
				.Build();
			using CancellationTokenSource limit = new(_buildTimeout);
			await image.CreateAsync(limit.Token);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static string Describe(Exception exception) => exception is OperationCanceledException
		? "timed out"
		: exception.GetType().Name + ": " + exception.Message.Split('\n')[0].Trim();

	private sealed record TelnetLabResolution(TelnetLab? Lab, string Reason, bool IsFailure)
	{
		public static TelnetLabResolution Available(TelnetLab lab) => new(lab, string.Empty, false);

		public static TelnetLabResolution Skipped(string reason) => new(null, reason, false);

		public static TelnetLabResolution Failed(string reason) => new(null, reason, true);
	}
}

/// <summary>
/// The real Telnet server of the Telnet rows: where to reach it and the account of its real login.
/// </summary>
/// <param name="Container">The container, for the tests that look at its processes.</param>
/// <param name="Host">The host to connect to.</param>
/// <param name="LoginPort">The published port of the <c>telnetd</c> that runs a real <c>login</c>.</param>
/// <param name="RawPort">The published port of the <c>telnetd</c> that serves a raw shell with no login.</param>
/// <param name="GappedPort">The published port of the <c>telnetd</c> whose login pauses between the echo of the user name and the password prompt.</param>
/// <param name="User">The account of the login.</param>
/// <param name="Password">The password of the account (random per run).</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Part of the public surface of the Telnet lab fixture that xunit injects into public test classes.")]
public sealed record TelnetLab(IContainer Container, string Host, int LoginPort, int RawPort, int GappedPort, string User, string Password)
{
	/// <summary>Creates the Cisco-style target of the real login (the driver reads <c>#</c> and <c>&gt;</c> prompts and answers the login prompts itself).</summary>
	/// <returns>The target.</returns>
	public DeviceTarget LoginTarget() => new(Host, LoginPort, "cisco_ios");

	/// <summary>Creates the Cisco-style target of the login that pauses between the echo of the user name and the password prompt.</summary>
	/// <returns>The target.</returns>
	public DeviceTarget GappedTarget() => new(Host, GappedPort, "cisco_ios");

	/// <summary>Creates the raw-shell target (the generic Telnet driver does no login and no session preparation).</summary>
	/// <returns>The target.</returns>
	public DeviceTarget RawTarget() => new(Host, RawPort, "generic");

	/// <summary>Polls the container until a process of the given exact name exists (or, with <paramref name="present"/> <see langword="false"/>, until none does), for at most 20 seconds.</summary>
	/// <param name="name">The process name, as <c>pgrep -x</c> matches it.</param>
	/// <param name="present">Whether to wait for the process to appear or to disappear.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	/// <exception cref="TimeoutException">The condition did not hold in time.</exception>
	public async Task WaitForProcessAsync(string name, bool present, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));
		try
		{
			while ((await ExecAsync($"pgrep -x {SshLabScripts.Quote(name)}", limit.Token)).ExitCode == 0 != present)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"Timed out after 20 s waiting for the process '{name}' to {(present ? "appear" : "disappear")}.");
		}
	}

	/// <summary>Runs a shell script in the container as root and returns whatever it did.</summary>
	/// <param name="script">The script, run with <c>sh -c</c>.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The exit code and the output.</returns>
	public async Task<ExecResult> ExecAsync(string script, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(script);

		return await Container.ExecAsync(["sh", "-c", script], cancellationToken);
	}
}
