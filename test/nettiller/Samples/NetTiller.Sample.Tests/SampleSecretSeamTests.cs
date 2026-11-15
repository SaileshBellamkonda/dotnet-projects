// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The secret decoders of the sample, through the registrations a host reads and the real client: which decoders the sample registers, that a second credential domain does not make a conflict of them, and that a password
/// given as a reference reaches the transport as the decoded value and never reaches a transcript. The device has no login, so the proof that a value arrives is the request the transport factory receives.
/// </summary>
public sealed class SampleSecretSeamTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Sample.Tests";

	private const string NAME = "NETTILLER_DEVICE_PASSWORD_FAKE";

	private const string REFERENCE = "secret:env:" + NAME;

	private const string VALUE = "hunter2-test";

	/// <summary>The text of the failure when a decoder has no value for the password; the helper that builds it is not public, the documentation of the decoder quotes the text.</summary>
	private const string NO_VALUE = "The secret decoder for the scheme 'env' has no value for the Password of the device credentials.";

	private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nettiller-sample-secret-seam-");

	/// <inheritdoc/>
	public void Dispose()
	{
		try
		{
			_root.Delete(recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_ = ex;
		}
	}

	/// <summary>A transport factory that remembers every request it was given and opens the connection the factory of the sample would open.</summary>
	/// <param name="inner">The factory of the sample.</param>
	private sealed class RecordingTransportFactory(SampleTransportFactory inner) : IDeviceTransportFactory
	{
		private readonly Lock _sync = new();

		private readonly List<DeviceTransportRequest> _requests = [];

		public IReadOnlyList<DeviceTransportRequest> Requests
		{
			get
			{
				lock (_sync)
				{
					return [.. _requests];
				}
			}
		}

		public string Name => inner.Name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			lock (_sync)
			{
				_requests.Add(request);
			}

			return inner.CreateAsync(request, cancellationToken);
		}
	}

	/// <summary>An environment that is one table and remembers every name it was asked for.</summary>
	private sealed class FakeEnvironment
	{
		private readonly Lock _sync = new();

		private readonly List<string> _asked = [];

		public IReadOnlyList<string> Asked
		{
			get
			{
				lock (_sync)
				{
					return [.. _asked];
				}
			}
		}

		public string? Get(string name)
		{
			lock (_sync)
			{
				_asked.Add(name);
			}

			return name switch
			{
				NAME => VALUE,
				"HOME" => "/fake/home",
				_ => null,
			};
		}
	}

	private static DeviceTarget Target(string password) => SampleHost.Target(password);

	private static ServiceProvider BuildWithRecorder(SampleParts sample, RecordingTransportFactory recorder)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample).UseCustomProtocol(OWNER, SampleTransportFactory.Descriptor, recorder);
		return services.BuildServiceProvider();
	}

	private static ServiceProvider BuildTwoDomains(SampleParts sample)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		return services.BuildServiceProvider();
	}

	private static string[] Schemes(IEnumerable<ISecretDecoder> decoders) => [.. decoders.Select(static decoder => decoder.Scheme)];

	[Fact]
	public void AddSample_WithoutADirectory_RegistersTheEnvironmentDecoderOnly()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		ISecretDecoder decoder = Assert.Single(provider.GetServices<ISecretDecoder>());

		Assert.IsType<EnvironmentSecretDecoder>(decoder);
		Assert.Equal("env", decoder.Scheme);
		Assert.Empty(provider.GetKeyedServices<ISecretDecoder>("lab"));
	}

	[Fact]
	public void AddSample_WithADirectory_RegistersTheEnvironmentDecoderAndTheFileDecoder()
	{
		SampleParts sample = new(secretsDirectory: _root.FullName);
		using ServiceProvider provider = SampleHost.Build(sample);

		ISecretDecoder[] decoders = [.. provider.GetServices<ISecretDecoder>()];

		Assert.Equal(["env", "file"], Schemes(decoders));
		Assert.IsType<EnvironmentSecretDecoder>(decoders[0]);
		Assert.IsType<FileSecretDecoder>(decoders[1]);
	}

	[Fact]
	public async Task AddSample_WithTheDeviceOnly_ConnectsToTheDevice_AndRegistersTheEnvironmentDecoderOnly()
	{
		LoopbackDevice device = new("lab> ");
		_ = device.Respond("show clock", "12:00:00");
		SampleParts sample = new(device);
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(SampleHost.Target(), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(1, device.Connections);
		Assert.Equal(["env"], Schemes(provider.GetServices<ISecretDecoder>()));
	}

	[Fact]
	public void AddSample_ForTwoCredentialDomains_RegistersTheSameDecodersInEach_AndTheOptionsStayValid()
	{
		SampleParts sample = new(secretsDirectory: _root.FullName);
		using ServiceProvider provider = BuildTwoDomains(sample);

		ISecretDecoder[] shared = [.. provider.GetServices<ISecretDecoder>()];
		ISecretDecoder[] lab = [.. provider.GetKeyedServices<ISecretDecoder>("lab")];
		NetTillerOptions defaultOptions = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions labOptions = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		Assert.Equal(["env", "file"], Schemes(shared));
		Assert.Equal(["env", "file"], Schemes(lab));
		Assert.Same(shared[0], lab[0]);
		Assert.Same(shared[1], lab[1]);
		// Reading the values above forces the binding and the validation of the options; those reads are the check.
		Assert.NotNull(defaultOptions);
		Assert.NotNull(labOptions);
		Assert.NotNull(provider.GetRequiredService<INetTillerClient>());
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerClient>("lab"));
	}

	/// <summary>
	/// Control for the test above: a second decoder for the scheme <c>env</c> in the same place is a problem that the options report, so a sample that registered a new decoder for every domain it is added to, in one place,
	/// would fail this way.
	/// </summary>
	[Fact]
	public void Validation_WithASecondEnvironmentDecoderInTheSamePlace_ReportsTheConflict()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample).AddSecretDecoder(new EnvironmentSecretDecoder());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		string problem = Assert.Single(failure.Failures);
		Assert.Contains("'env'", problem, StringComparison.Ordinal);
	}

	[Fact]
	public void AddSample_CalledTwiceForOneDomain_RegistersOneDecoder()
	{
		SampleParts sample = new(secretsDirectory: _root.FullName);
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.AddSampleParts(sample).AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["env", "file"], Schemes(provider.GetServices<ISecretDecoder>()));
	}

	[Fact]
	public async Task SendCommand_WithAPasswordThatIsAnEnvironmentReference_GivesTheTransportTheDecodedValue()
	{
		FakeEnvironment environment = new();
		SampleParts sample = new(environmentReader: environment.Get);
		RecordingTransportFactory recorder = new(new SampleTransportFactory(sample.Device));
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = BuildWithRecorder(sample, recorder);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(Target(REFERENCE), "show clock", cancellationToken: SampleHost.Ct);

		DeviceTransportRequest request = Assert.Single(recorder.Requests);
		Assert.Equal(VALUE, request.Password);
		Assert.Equal([NAME], environment.Asked);
		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	[Fact]
	public async Task SendCommand_WithAPasswordThatIsAFileReference_GivesTheTransportTheTextOfTheFile()
	{
		await File.WriteAllTextAsync(Path.Combine(_root.FullName, "device-password-fake"), VALUE + "\r\n", SampleHost.Ct);
		SampleParts sample = new(secretsDirectory: _root.FullName);
		RecordingTransportFactory recorder = new(new SampleTransportFactory(sample.Device));
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = BuildWithRecorder(sample, recorder);

		_ = await SampleHost.Client(provider).SendCommandAsync(Target("secret:file:device-password-fake"), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Equal(VALUE, Assert.Single(recorder.Requests).Password);
	}

	[Fact]
	public async Task SendCommand_WhenTheDevicePrintsTheDecodedPassword_GivesTheTranscriptSinkTextWithoutIt()
	{
		SampleParts sample = new(environmentReader: new FakeEnvironment().Get);
		_ = sample.Device.Respond("show banner", $"Welcome back {VALUE} to the loopback");
		using ServiceProvider provider = SampleHost.Build(sample);

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(Target(REFERENCE), "show banner", cancellationToken: SampleHost.Ct);

		RecordedTranscript session = Assert.Single(sample.Transcripts.Sessions);
		string transcript = string.Concat(session.Entries.Select(static entry => entry.Text));
		Assert.Contains("Welcome back", transcript, StringComparison.Ordinal);
		Assert.DoesNotContain(VALUE, transcript, StringComparison.Ordinal);
		Assert.DoesNotContain(NAME, transcript, StringComparison.Ordinal);
		// The result of the command is the text of the device as it was, which is not what a sink stores.
		Assert.Contains(VALUE, result.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SendCommand_WithAReferenceToAVariableOutsideThePrefix_FailsWithTheFixedText_AndConnectsToNothing()
	{
		FakeEnvironment environment = new();
		SampleParts sample = new(environmentReader: environment.Get);
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SampleHost.Client(provider).SendCommandAsync(Target("secret:env:HOME"), "show clock", cancellationToken: SampleHost.Ct));

		Assert.Equal(NO_VALUE, failure.Message);
		Assert.DoesNotContain("HOME", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("/fake/home", failure.Message, StringComparison.Ordinal);
		Assert.Empty(environment.Asked);
		Assert.Equal(0, sample.Device.Connections);
		Assert.Empty(sample.Audit.Events);
	}

	[Fact]
	public async Task SendCommand_WithAFileReferenceAndNoDirectory_FailsBecauseNoDecoderServesTheScheme()
	{
		SampleParts sample = new(environmentReader: new FakeEnvironment().Get);
		using ServiceProvider provider = SampleHost.Build(sample);

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			async () => await SampleHost.Client(provider).SendCommandAsync(Target("secret:file:device-password-fake"), "show clock", cancellationToken: SampleHost.Ct));

		Assert.Contains("'file'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("device-password-fake", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, sample.Device.Connections);
	}

	[Fact]
	public async Task SendCommand_ThroughAKeyedDomain_DecodesWithTheDecodersOfTheSample()
	{
		SampleParts sample = new(environmentReader: new FakeEnvironment().Get);
		RecordingTransportFactory recorder = new(new SampleTransportFactory(sample.Device));
		_ = sample.Device.Respond("show clock", "12:00:00");
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseTextExtractTemplates(static _ => { }).AddSampleParts(sample).UseCustomProtocol(OWNER, SampleTransportFactory.Descriptor, recorder);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target(REFERENCE), "show clock", cancellationToken: SampleHost.Ct);

		Assert.Equal(VALUE, Assert.Single(recorder.Requests).Password);
	}
}
