// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Recordings

	/// <summary>
	/// Verifies that options that redact command output and name a session log directory fail their validation, so no client is made.
	/// </summary>
	[Fact]
	public void ASessionLogDirectory_WithTheSwitchOn_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, static options => options.SessionLogDirectory = NeverWrittenDirectory);

		// Act
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => Client(provider));

		// Assert
		Assert.Contains(RECORDING_REFUSAL, refused.Failures);
	}

	/// <summary>
	/// Verifies that a client that is made from options nobody validated refuses a session log directory too.
	/// </summary>
	[Fact]
	public void ASessionLogDirectory_WithTheSwitchOn_IsRefusedByTheClient()
	{
		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
		{
			using ClientRig rig = new(static options =>
			{
				options.RedactCommandOutput = true;
				options.SessionLogDirectory = NeverWrittenDirectory;
			});
		});

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
	}

	/// <summary>
	/// Verifies that a transcript sink, however it was registered, refuses the client of a domain that redacts its command output.
	/// </summary>
	/// <param name="way">How the sink is registered.</param>
	[Theory]
	[InlineData("type")]
	[InlineData("instance")]
	[InlineData("container")]
	public void ATranscriptSink_WithTheSwitchOn_RefusesTheClient(string way)
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, before: RegisterSink(way), build: AddSink(way));

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Client(provider));

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
	}

	/// <summary>
	/// Verifies that a transcript sink of one credential domain refuses that domain and not another one.
	/// </summary>
	[Fact]
	public void ATranscriptSinkOfOneDomain_RefusesThatDomainOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton<IDeviceSessionFactory>(new ScriptedDeviceFarm(time).Factory);
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.RedactCommandOutput = true, "lab")
			.UseSshLikeProtocol()
			.ConfigureObservability(static observability => observability.AddTranscriptSink(new SilentSink()));
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.RedactCommandOutput = true, "prod").UseSshLikeProtocol();
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		INetTillerClient other = provider.GetRequiredKeyedService<INetTillerClient>("prod");

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
		Assert.NotNull(other);
	}

	/// <summary>
	/// Verifies that without redaction a session log directory and a transcript sink are taken as before.
	/// </summary>
	/// <param name="way">How the recording is switched on.</param>
	[Theory]
	[InlineData("directory")]
	[InlineData("type")]
	[InlineData("instance")]
	[InlineData("container")]
	public void ARecording_WithTheSwitchOff_IsTaken(string way)
	{
		// Arrange
		ServiceProvider provider = Container(redact: false, way == "directory" ? static options => options.SessionLogDirectory = NeverWrittenDirectory : null, before: RegisterSink(way), build: AddSink(way));

		// Act
		INetTillerClient client = Client(provider);

		// Assert
		Assert.NotNull(client);
	}

	/// <summary>
	/// Verifies that a session that redacts its output is not opened with a session log or a transcript sink: nothing is written to the device or to the recording, and the transport is closed.
	/// </summary>
	/// <param name="textLog">Whether the recording is the plain text log; otherwise it is the sink.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CreateAsync_OfARedactedSessionWithARecording_ClosesTheTransportAndThrows(bool textLog)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		using StringWriter log = new();
		SilentSink sink = new();
		DeviceConnectionOptions options = DirectOptions(time, textLog ? log : null, textLog ? null : sink, ConfigRedaction.Default);

		// Act
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(async () => await DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.StartsWith(RECORDING_REFUSAL, refused.Message, StringComparison.Ordinal);
		Assert.Equal("options", refused.ParamName);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(string.Empty, log.ToString());
		Assert.Equal(0, sink.Opened);
	}

	/// <summary>
	/// Verifies that a session that does not redact its output keeps its session log.
	/// </summary>
	[Fact]
	public async Task CreateAsync_OfASessionThatDoesNotRedact_KeepsItsTranscriptWriter()
	{
		// Arrange
		ManualTimeProvider time = new();
		using StringWriter log = new();

		// Act
		await using (DeviceSession session = await DeviceSession.CreateAsync(Cisco(time), DirectOptions(time, log, sink: null, redaction: null), Ct))
		{
			_ = await session.SendCommandAsync("show host", cancellationToken: Ct);
		}

		// Assert
		Assert.Contains("hostname r3", log.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session to which a factory with options of its own gave a recording is closed and not handed out.
	/// </summary>
	[Fact]
	public async Task ASessionThatAFactoryGivesARecording_IsClosedAndNotHandedOut()
	{
		// Arrange
		using StringWriter log = new();
		RebuildingSessionFactory? factory = null;
		ServiceProvider provider = Container(redact: true, wrap: (inner, time) => factory = new RebuildingSessionFactory(inner, time, log));

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct));

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await factory!.Last!.SendCommandAsync(SHOW, cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that without redaction such a factory serves the command as before.
	/// </summary>
	[Fact]
	public async Task ASessionThatAFactoryGivesARecording_IsUsedWhileTheSwitchIsOff()
	{
		// Arrange
		using StringWriter log = new();
		ServiceProvider provider = Container(redact: false, wrap: (inner, time) => new RebuildingSessionFactory(inner, time, log));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(RAW, Normalized(result.Output));
		Assert.NotEmpty(log.ToString());
	}

	#endregion
}
