// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

using System.Diagnostics.CodeAnalysis;

// Parallelization is disabled due to a known issue with GitHub-hosted runners:
// https://github.com/actions/runner-images/issues/13888.
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes and collection definitions.")]
[CollectionDefinition(nameof(WindowsContainerTest), DisableParallelization = true)]
public static class WindowsContainerTestCollectionDefinition;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class WindowsContainerTest : IAsyncLifetime
{
	private readonly IContainer _container;

	private WindowsContainerTest(IContainer container)
	{
		_container = container;
	}

	public async ValueTask InitializeAsync()
	{
		await _container.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[SkipOnLinuxEngine]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Windows))]
	public void ContainerIsRunning()
	{
		Assert.Equal(TestcontainersStates.Running, _container.State);
	}

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _container.DisposeAsync();
	}

	[UsedImplicitly]
	[Collection(nameof(WindowsContainerTest))]
	public sealed class UntilCommandIsCompleted : WindowsContainerTest
	{
		public UntilCommandIsCompleted()
			: base(new ContainerBuilder(CommonImages.ServerCore)
				.WithEntrypoint("PowerShell", "-NoLogo", "-Command")
				.WithCommand("Start-Sleep -Seconds 120")
				.WithWaitStrategy(Wait.ForWindowsContainer().UntilCommandIsCompleted("Exit(-Not(Test-Path -Path 'C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe'))"))
				.Build())
		{
		}
	}

	[UsedImplicitly]
	[Collection(nameof(WindowsContainerTest))]
	public sealed class UntilInternalTcpPortIsAvailable : WindowsContainerTest
	{
		public UntilInternalTcpPortIsAvailable()
			: base(new ContainerBuilder(CommonImages.ServerCore)
				.WithEntrypoint("PowerShell", "-NoLogo", "-Command")
				.WithCommand("$tcpListener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, 8080); $tcpListener.Start(); Start-Sleep -Seconds 120")
				.WithWaitStrategy(Wait.ForWindowsContainer().UntilInternalTcpPortIsAvailable(8080))
				.Build())
		{
		}
	}

	[UsedImplicitly]
	[Collection(nameof(WindowsContainerTest))]
	public sealed class UntilExternalTcpPortIsAvailable : WindowsContainerTest
	{
		public UntilExternalTcpPortIsAvailable()
			: base(new ContainerBuilder(CommonImages.ServerCore)
				.WithPortBinding(8080, true)
				.WithEntrypoint("PowerShell", "-NoLogo", "-Command")
				.WithCommand("$tcpListener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, 8080); $tcpListener.Start(); Start-Sleep -Seconds 120")
				.WithWaitStrategy(Wait.ForWindowsContainer().UntilExternalTcpPortIsAvailable(8080))
				.Build())
		{
		}
	}
}
