// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A network process that does not fit the monitor is refused, with the difference named.</summary>
/// <remarks>
/// <para>The processes are the separation test host, which builds a server with the built-in features.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ManifestTests
{
	private const string HOST = "GoldBull.Ssh.SeparationHost";
	private const string EXTRA_SUBSYSTEM = "--extra-subsystem";

	private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

	/// <summary>TC-SEPARATION-005: the same build with the same names is welcomed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-005")]
	public async Task Manifest_SameNames_IsAccepted()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServiceProvider monitor = Monitor(subsystem: null);

		await CheckAsync(Command(), monitor);
	}

	/// <summary>TC-SEPARATION-006: a name only the network process has stops the start and is named.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-006")]
	public async Task Manifest_ExtraName_IsRefusedAndNamed()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServiceProvider monitor = Monitor(subsystem: null);

		InvalidOperationException refused = await RefusedAsync(Command(EXTRA_SUBSYSTEM), monitor);

		Assert.Contains("Only in the network process: subsystem separation-extra.", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-007: a name only the monitor has stops the start and is named.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-007")]
	public async Task Manifest_MissingName_IsRefusedAndNamed()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServiceProvider monitor = Monitor("only-in-the-monitor");

		InvalidOperationException refused = await RefusedAsync(Command(), monitor);

		Assert.Contains("Missing in the network process: subsystem only-in-the-monitor.", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-008: another protocol version or another build is refused.</summary>
	/// <param name="version">The version the hello says.</param>
	/// <param name="sameBuild">Whether it says the build of the monitor.</param>
	/// <param name="expected">What the message names.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-SEPARATION-008")]
	[InlineData(2U, true, "protocol version")]
	[InlineData(1U, false, "another build")]
	public async Task Manifest_OtherVersionOrBuild_IsRefused(uint version, bool sameBuild, string expected)
	{
		ArrayBufferWriter<byte> hello = new();
		SshMonitorCodec.Write(
			new SshMonitorHello { ProtocolVersion = version, Build = sameBuild ? SshServerHandshake.Build : "other" },
			hello);
		using MemoryStream channel = new();
		channel.Write(hello.WrittenSpan);
		channel.Position = 0;
		SshMonitorGate gate = new(new SshMonitorStateMachine(TimeProvider.System), audit: null, guard: null, remoteEndPoint: null, static () => { });

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => SshServerHandshake.AcceptAsync(gate, channel, [], [1], TestContext.Current.CancellationToken));

		Assert.Contains(expected, refused.Message, StringComparison.Ordinal);
		// Nothing was answered: the channel holds the hello only.
		Assert.Equal(hello.WrittenCount, channel.Length);
	}

	/// <summary>TC-WINDOWS-023: the reason a network process refuses its identity reaches the monitor's message.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-023")]
	public async Task Manifest_RefusedIdentity_NamesTheReason()
	{
		const string REASON = "Failed: integrity. User S-1-5-19; integrity 8192.";
		using MemoryStream channel = new();
		await SshServerHandshake.RefuseAsync(channel, REASON, TestContext.Current.CancellationToken);
		channel.Position = 0;
		SshMonitorGate gate = new(new SshMonitorStateMachine(TimeProvider.System), audit: null, guard: null, remoteEndPoint: null, static () => { });

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => SshServerHandshake.AcceptAsync(gate, channel, [], [1], TestContext.Current.CancellationToken));

		Assert.Contains(REASON, refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-009: a running network process has no diagnostic socket of the runtime.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-009")]
	public async Task Manifest_RunningProcess_HasNoDiagnosticSocket()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using SshNetworkProcess process = await StartAsync(Command());

		// The hello has arrived and no answer is sent, so the runtime of the process is up and waiting.
		SshMonitorMessage? hello = await SshMonitorCodec
			.ReadAsync(process.Channel, SshMonitorSender.NetworkProcess, TestContext.Current.CancellationToken)
			.AsTask()
			.WaitAsync(Wait, TestContext.Current.CancellationToken);

		Assert.IsType<SshMonitorHello>(hello);

		// The runtime names its diagnostic endpoint after the process: a pipe on Windows, a socket in /tmp on Linux.
		if (OperatingSystem.IsWindows())
		{
			Assert.DoesNotContain(
				Directory.EnumerateFiles(@"\\.\pipe\"),
				pipe => pipe.EndsWith($"dotnet-diagnostic-{process.Id}", StringComparison.Ordinal));
		}
		else
		{
			Assert.Empty(Directory.GetFiles("/tmp", $"dotnet-diagnostic-{process.Id}-*"));
		}
	}

	/// <summary>TC-SEPARATION-010: a separated server whose network process differs does not start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-010")]
	public async Task Start_ProcessThatDiffers_FailsNamingTheDifference()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServerHost host = new(Separated(Command(EXTRA_SUBSYSTEM)));

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => host.StartServicesAsync(TestContext.Current.CancellationToken));

		Assert.Contains("subsystem separation-extra", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-SEPARATION-011: a separated server serves no connection that a caller hands it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-011")]
	public async Task Serve_Separated_IsNotSupported()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServerHost host = new(Separated(Command()));
		await host.StartServicesAsync(TestContext.Current.CancellationToken);
		(InMemoryCarrier client, InMemoryCarrier given) = InMemoryCarrier.CreatePair();
		await using (client)
		{
			await Assert.ThrowsAsync<NotSupportedException>(
				() => host.CarrierServer.ServeAsync(given, TestContext.Current.CancellationToken).AsTask());

			Assert.Empty(host.Connections.List());
		}
	}

	/// <summary>TC-SEPARATION-042: a network process whose registration holds a host key does not start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-042")]
	public async Task Manifest_ProcessWithAHostKey_IsRefused()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServiceProvider monitor = Monitor(subsystem: null);

		InvalidOperationException refused = await RefusedAsync(Command("--host-key"), monitor);

		Assert.Contains("did not say hello", refused.Message, StringComparison.Ordinal);
	}

	private static Action<ISshServerBuilder> Separated(SshNetworkCommand command) =>
		builder => builder.Services.Configure<SshServerSeparationOptions>(options =>
		{
			options.Enabled = true;
			options.KeepsIdentity = true;
			options.Command = command;
		});

	[SupportedOSPlatform("linux")]
	[SupportedOSPlatform("windows")]
	private static Task<InvalidOperationException> RefusedAsync(SshNetworkCommand command, IServiceProvider monitor) =>
		Assert.ThrowsAsync<InvalidOperationException>(() => CheckAsync(command, monitor));

	// A Windows process runs unrestricted here, as a Linux one keeps the identity of the test.
	[SupportedOSPlatform("linux")]
	[SupportedOSPlatform("windows")]
	private static Task CheckAsync(SshNetworkCommand command, IServiceProvider monitor) =>
		OperatingSystem.IsWindows()
			? SshNetworkCheck.RunWindowsAsync(command, monitor, name: null, restricted: false, Wait, accounts: false, TestContext.Current.CancellationToken)
			: OperatingSystem.IsLinux()
				? SshNetworkCheck.RunAsync(command, monitor, name: null, account: null, Wait, accounts: false, TestContext.Current.CancellationToken)
				: throw new PlatformNotSupportedException();

	[SupportedOSPlatform("linux")]
	[SupportedOSPlatform("windows")]
	private static Task<SshNetworkProcess> StartAsync(SshNetworkCommand command) =>
		OperatingSystem.IsWindows()
			? SshWindowsNetworkLauncher.StartAsync(
				command.Path,
				SshNetworkArguments.Compose(command, SshNetworkArguments.CHECK, serverName: null, account: null, restricted: false),
				restricted: false,
				cancellationToken: TestContext.Current.CancellationToken)
			: OperatingSystem.IsLinux()
				? SshNetworkLauncher.StartAsync(command.Path, SshNetworkArguments.Compose(command, SshNetworkArguments.CHECK, serverName: null, account: null))
				: throw new PlatformNotSupportedException();

	private static SshNetworkCommand Command(params string[] suffix) =>
		new(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? HOST + ".exe" : HOST), []) { Suffix = suffix };

	private static ServiceProvider Monitor(string? subsystem)
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();

		if (subsystem is not null)
		{
			builder.ConfigureChannels(channels => channels.AddSubsystem("test", new Named(subsystem)));
		}

		return services.BuildServiceProvider();
	}

	private sealed class Named(string name) : ISshSubsystem
	{
		public string Name { get; } = name;

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
