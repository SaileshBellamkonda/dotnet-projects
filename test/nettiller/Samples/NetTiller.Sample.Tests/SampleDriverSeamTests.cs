// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The seams that ride on the driver of the sample: the port-state profile that the descriptor carries, the file-transfer command set that the descriptor names, and the command that reads the configuration.
/// </summary>
public sealed class SampleDriverSeamTests
{
	private const string COMMAND_SET_NAME = "loopback";

	private static readonly byte[] _content = [1, 2, 3];

	private static FileTransferRequest Upload(string remotePath, string? fileSystem = null) => new()
	{
		Direction = FileTransferDirection.Put,
		RemotePath = remotePath,
		Content = _content,
		FileSystem = fileSystem,
	};

	[Fact]
	public void GetPortStateProfile_ForTheDeviceTypeOfTheSample_ReturnsTheProfileOfItsDescriptor()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ResolvedPortStateProfile? resolved = provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(SampleNames.DEVICE_TYPE);

		Assert.NotNull(resolved);
		Assert.Equal("show interface {interface}", resolved.Profile.StatusCommand);
		Assert.Equal(["show interface {interface}"], resolved.Profile.DiagnosticCommands);
		Assert.False(resolved.Profile.SupportsRemediation);
		Assert.False(resolved.CommitAfter);
		Assert.False(resolved.SharedCandidate);
	}

	[Fact]
	public void GetPortStateProfile_ForABuiltInPlatform_IsNotDisturbedByTheSample()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		ResolvedPortStateProfile? linux = registry.GetPortStateProfile("linux");

		Assert.NotNull(linux);
		Assert.Equal("ip link show {interface}", linux.Profile.StatusCommand);
	}

	[Fact]
	public void GetPortStateProfile_WithTheSampleInTwoCredentialDomains_StillReturnsTheProfile()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		ResolvedPortStateProfile? resolved = provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(SampleNames.DEVICE_TYPE);

		Assert.NotNull(resolved);
		Assert.Equal("show interface {interface}", resolved.Profile.StatusCommand);
	}

	[Fact]
	public void TryGetFileTransferCommandSet_ForTheNameTheDescriptorGives_ReturnsTheCommandSetOfTheSample()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		Assert.True(registry.TryGetPlatform(SampleNames.DEVICE_TYPE, out PlatformDescriptor? platform));
		Assert.Equal(COMMAND_SET_NAME, platform.FileTransferPlatform);
		Assert.True(registry.TryGetFileTransferCommandSet(platform.FileTransferPlatform, out FileTransferCommandSet? commandSet));
		Assert.Equal(COMMAND_SET_NAME, commandSet.Name);
		Assert.Equal("mem:", commandSet.DefaultFileSystem);
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out _));
	}

	[Fact]
	public async Task TransferFile_WithAFileSystemTheCommandSetDoesNotKnow_IsRefusedByTheCommandSet_BeforeAnythingIsOpened()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(
			async () => await SampleHost.Client(provider).TransferFileAsync(SampleHost.Target(), Upload("a.txt", fileSystem: "disk:"), SampleHost.Ct));

		Assert.Contains("mem:", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, sample.Device.Connections);
		Assert.Empty(sample.Approvals.Kinds);
	}

	[Fact]
	public async Task TransferFile_ToTheFileSystemOfTheCommandSet_GetsPastThePlanAndConnects_AndEndsWhereTheTransportCannotOpenAFileChannel()
	{
		// The plan, which the command set judges, comes before the connection; the shell connects, and then the file channel of a platform that cannot share the shell connection is a connection without a shell, which the
		// sample transport refuses. The message tells that this refusal, and not the one of the plan, is what ended the transfer.
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () => await SampleHost.Client(provider).TransferFileAsync(SampleHost.Target(), Upload("mem:/a.txt"), SampleHost.Ct));

		Assert.Equal(SampleTransportFactory.NO_SHELL_MESSAGE, failure.Message);
		Assert.Equal(1, sample.Device.Connections);
		Assert.Equal(0, sample.Device.OpenConnections);
		Assert.Equal([DeviceOperationKind.TransferFile], sample.Approvals.Kinds);
	}

	[Fact]
	public async Task GetConfig_RunsTheRetrievalCommandOfTheDescriptor()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show running-config", "hostname loopback\n!\nend");
		using ServiceProvider provider = SampleHost.Build(sample);

		ConfigSnapshot snapshot = await SampleHost.Client(provider).GetConfigAsync(SampleHost.Target(), ConfigSource.Running, SampleHost.Ct);

		Assert.Contains("show running-config", sample.Device.Commands);
		Assert.Contains("hostname loopback", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(SampleNames.DEVICE_TYPE, snapshot.DeviceType);
		Assert.Equal(ConfigSource.Running, snapshot.Source);
	}
}
