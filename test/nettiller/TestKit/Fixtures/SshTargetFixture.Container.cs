// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.NetTiller.TestKit.Fixtures;

public sealed partial class SshTargetFixture
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container is owned by the fixture and disposed in DisposeAsync, or here when the start fails.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: no Docker engine is a skip, a container that cannot be started on an engine that answers, or one that started but is unusable, is a failure.")]
	private async Task<SshTargetResolution> StartContainerAsync()
	{
		string? configuredImage = _environment(IMAGE_VARIABLE);
		string image = string.IsNullOrWhiteSpace(configuredImage) ? DEFAULT_IMAGE : configuredImage.Trim();
		try
		{
			_ = new DockerImage(image);
		}
		catch (ArgumentException ex)
		{
			// Not a Docker problem: parsing a reference needs no daemon, so a value that does not parse is a mistake in the developer's setup, and a skip would hide it.
			return SshTargetResolution.Failed($"{IMAGE_VARIABLE} is set to '{image}', which is not a valid container image reference ({Describe(ex)}). Unset it to use the default image ({DEFAULT_IMAGE}).");
		}

		// Only now is Docker asked about: a bring-your-own host and a malformed image setting never need the engine. No engine is the one thing that makes this tier a skip.
		DockerEngineStatus engine = await _engineProbe(CancellationToken.None);
		if (!engine.IsAvailable)
		{
			return SshTargetResolution.Unavailable($"{engine.Reason} Set {HOST_VARIABLE} (with {HOST_KEY_VARIABLE}, {USER_VARIABLE}, {PASSWORD_VARIABLE}) to test against your own server instead.");
		}

		string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
		string name = "nt-it-standalone-" + Guid.NewGuid().ToString("N")[..8];
		IOpenSshContainer? container = null;

		try
		{
			try
			{
				container = _containerFactory(image, name, password);

				using CancellationTokenSource start = new(_startTimeout);
				await container.StartAsync(start.Token);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The engine answered, so this is not a missing Docker: no image that can be pulled, an unreachable resource reaper, a start that timed out. The tier must not silently disappear.
				return SshTargetResolution.Failed(
					$"No OpenSSH container could be started although the Docker engine is reachable ({Describe(ex)}). {Hint()} Set {HOST_VARIABLE} (with {HOST_KEY_VARIABLE}, {USER_VARIABLE}, {PASSWORD_VARIABLE}) to test against your own server instead.");
			}

			try
			{
				using CancellationTokenSource exec = new(_stepTimeout);
				ExecResult keyResult = await container.ExecAsync(["ssh-keygen", "-lf", HOST_KEY_FILE], exec.Token);
				string? fingerprint = keyResult.ExitCode == 0 ? NormalizeFingerprint(keyResult.Stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(static part => part.StartsWith("SHA256:", StringComparison.Ordinal))) : null;
				if (fingerprint is null)
				{
					return SshTargetResolution.Failed($"The OpenSSH container {name} started, but `ssh-keygen -lf {HOST_KEY_FILE}` in it did not print a SHA256 fingerprint (exit code {keyResult.ExitCode}): {keyResult.Stderr}");
				}

				SshTarget target = new(
					container.Hostname,
					container.GetMappedPublicPort(SSH_PORT),
					CONTAINER_USER,
					password,
					password,
					"linux",
					fingerprint,
					SshTargetSource.Container,
					WritesAllowed: true,
					$"container {name} ({image})");

				// Cross-check: the key the server presents over the wire is the key `ssh-keygen` printed from inside the container, pinned Strict. sshd may still be starting: retried briefly.
				string? unreachable = await WaitUntilReachableAsync(target);
				if (unreachable is not null)
				{
					return SshTargetResolution.Failed($"The OpenSSH container {name} started, but a pinned connection to it failed: {unreachable}. {StartedHint()}");
				}

				_container = container;
				container = null;
				return SshTargetResolution.Available(target);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The container runs, so this is not a missing Docker: something about the server or the fixture is broken, and the tier must not silently disappear.
				return SshTargetResolution.Failed($"The OpenSSH container {name} started, but it could not be prepared for the tests: {Describe(ex)}. {StartedHint()}");
			}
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

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the container and disposes it.")]
	private static DockerOpenSshContainer CreateDockerContainer(string image, string name, string password) => new(new ContainerBuilder(image)
		.WithName(name)
		.WithLabel("goldbull.nettiller.it", "standalone-tests")
		.WithEnvironment("PUID", "1000")
		.WithEnvironment("PGID", "1000")
		.WithEnvironment("TZ", "Etc/UTC")
		.WithEnvironment("PASSWORD_ACCESS", "true")
		.WithEnvironment("USER_NAME", CONTAINER_USER)
		.WithEnvironment("USER_PASSWORD", password)
		.WithEnvironment("SUDO_ACCESS", "true")
		.WithPortBinding(SSH_PORT, true)
		.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(READY_MESSAGE))
		.Build());

	private static async Task<DeviceProbeResult> ProbeAsync(SshTarget target, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(target.Apply).UseSshProtocol(target.ApplySsh);
		using ServiceProvider provider = services.BuildServiceProvider();
		return await provider.GetRequiredService<INetTillerClient>().TestConnectionAsync(target.ToDeviceTarget(), cancellationToken);
	}

	internal static string? NormalizeFingerprint(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		string trimmed = value.Trim();
		if (trimmed.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
		{
			trimmed = trimmed["SHA256:".Length..];
		}

		trimmed = trimmed.TrimEnd('=');
		return trimmed.Length == 43 ? trimmed : null;
	}

	private static string Describe(Exception exception) => exception is OperationCanceledException
		? "timed out"
		: exception.GetType().Name + ": " + exception.Message.Split('\n')[0].Trim();

	private static string StartedHint() =>
		$"If the container's published port is not reachable from this machine (a Docker daemon on another host, or one that WSL shares from Windows), set {HOST_OVERRIDE_HINT} in the environment.";

	private static string Hint() =>
		$"If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), set {HOST_OVERRIDE_HINT} in the environment.";
}
