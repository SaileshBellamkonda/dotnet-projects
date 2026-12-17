// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Ssh;

namespace GoldBull.NetTiller.Testing;

public sealed partial class RecordingTransportTests
{
	/// <summary>
	/// Verifies what the registration that replaces the session factory hands to the factory it runs: a container whose transport factories of the credential domain come back wrapped, whichever way they are asked for, and still named by their protocol's key,
	/// while the transport factories of any other domain, a keyed service that is not the list of factories, and every other service are the container's own.
	/// </summary>
	/// <param name="domain">The service key of the builder that adds the recording, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_AroundAFactoryRegistration_WrapsTheTransportFactoriesOfItsDomainOnly(string? domain)
	{
		// Arrange
		ManualTimeProvider time = new();
		StubTransportFactory plain = new("ssh");
		StubTransportFactory lab = new("ssh");
		StubTransportFactory third = new("ssh");
		StubTransportFactory upper = new("ssh");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("lab2", third);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("LAB", upper);
		INetTillerBuilder host = services.AddHost(Options()).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), plain);
		INetTillerBuilder labHost = services.AddNetTiller(Options(), serviceKey: "lab").UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view))
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, (provider, _) => CaptureOnCreation(provider, domain, view => seen = view));
		_ = (domain is null ? host : labHost).ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		_ = domain is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(domain);
		IServiceProvider view = seen!;
		IKeyedServiceProvider keyed = Assert.IsAssignableFrom<IKeyedServiceProvider>(view);
		IDeviceTransportFactory[] unkeyedList = [.. view.GetServices<IDeviceTransportFactory>()];
		IDeviceTransportFactory[] keyedList = [.. view.GetKeyedServices<IDeviceTransportFactory>("lab")];
		IEnumerable<IDeviceTransportFactory> keyedOptional = Assert.IsAssignableFrom<IEnumerable<IDeviceTransportFactory>>(keyed.GetKeyedService(typeof(IEnumerable<IDeviceTransportFactory>), "lab"));
		IEnumerable<IDeviceTransportFactory> keyedRequired = Assert.IsAssignableFrom<IEnumerable<IDeviceTransportFactory>>(keyed.GetRequiredKeyedService(typeof(IEnumerable<IDeviceTransportFactory>), "lab"));

		// Assert
		StubTransportFactory[] expectedWrapped = domain is null ? [plain] : [lab];
		IDeviceTransportFactory[] wrapped = domain is null ? unkeyedList : keyedList;
		IDeviceTransportFactory[] untouched = domain is null ? keyedList : unkeyedList;
		IDeviceTransportFactory own = domain is null ? lab : plain;
		Assert.Equal(("ssh", false), (Assert.Single(wrapped).Name, ReferenceEquals(wrapped[0], expectedWrapped[0])));
		Assert.Same(own, Assert.Single(untouched));
		Assert.Equal(domain is null, keyedOptional.Single() == lab);
		Assert.Equal(domain is null, keyedRequired.Single() == lab);
		Assert.Same(lab, keyed.GetKeyedService(typeof(IDeviceTransportFactory), "lab"));
		Assert.Same(third, Assert.Single(view.GetKeyedServices<IDeviceTransportFactory>("lab2")));
		Assert.Same(upper, Assert.Single(view.GetKeyedServices<IDeviceTransportFactory>("LAB")));
		Assert.Same(time, view.GetService(typeof(TimeProvider)));
	}

	/// <summary>
	/// Verifies that the SSH protocol, selected after the verb with its own verb, is the one the recorder wraps: a connection to a port that nothing listens on reaches the transport factory of SSH by its key and fails there with a connection failure, not with
	/// the refusal of a missing transport, and a connection that failed leaves no recording.
	/// </summary>
	[Fact]
	public async Task AddRecording_BeforeUseSshProtocol_ReachesTheSshFactoryByItsKey()
	{
		// Arrange
		int port = LoopbackPorts.ReserveClosed();
		ServiceCollection services = new();
		_ = services.AddHost(options =>
			{
				Options(withKey: false)(options);
				options.ConnectionTimeout = TimeSpan.FromSeconds(10);
			})
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny);
		ServiceProvider provider = Build(services);

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("127.0.0.1", port, Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(failure);
		Assert.Empty(await RecordingTextsAsync());
		Assert.Equal("ssh", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
	}

	/// <summary>
	/// Verifies that the refusal of a missing directory comes from the recorder that stands in front of the transport factory of SSH: the verb that selects SSH after the recorder leaves it in front of the factory, so a connection is refused with the fixed text of the recorder before the SSH
	/// factory is asked to connect, and not with a connection failure of the SSH factory.
	/// </summary>
	[Fact]
	public async Task AddRecording_BeforeUseSshProtocol_WithoutADirectory_RefusesBeforeTheSshFactory()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options(withDirectory: false, withKey: false))
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny);
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("127.0.0.1", LoopbackPorts.ReserveClosed(), Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NO_DIRECTORY, failure.Message);
	}

	/// <summary>
	/// Verifies that a recording that cannot be written fails the connection before anything is opened instead of leaving a session with no recording: the recordings folder cannot be created because a file stands where it should be.
	/// </summary>
	[Fact]
	public async Task AddRecording_WhenTheRecordingsFolderCannotBeCreated_FailsTheConnectionBeforeOpeningAnything()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()));
		_ = Directory.CreateDirectory(_directory);
		await File.WriteAllTextAsync(RecordingsDirectory, "a file where the folder should be", Ct);

		// Act
		_ = await Assert.ThrowsAnyAsync<IOException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct));

		// Assert
		Assert.Empty(device.Requests);
	}

	/// <summary>
	/// Verifies that a keyed domain that has no session factory of its own while the default domain has a session factory that the host selected is not left unrecorded in silence: creating its session factory fails with a fixed message that names the domain.
	/// </summary>
	[Fact]
	public void AddRecording_OnAKeyedDomainThatSharesTheSessionFactoryOfTheDefaultDomain_FailsWhenItIsCreated()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options()).UseSessionFactory<RefusingSessionFactory>();
		_ = services.AddNetTiller(Options(), serviceKey: "lab")
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), new StubTransportFactory("ssh"))
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));

		// Assert
		Assert.Equal("The recording cannot be applied to the credential domain 'lab': its session factory did not take its transport factories from the container.", failure.Message);
	}

	/// <summary>
	/// Verifies that a session factory that the host registered as a factory but that never takes its transport factories from the container is not left unrecorded in silence: creating it fails with a fixed message that names the domain.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_AroundAFactoryThatBuildsItsOwnTransports_FailsWhenItIsCreated(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost(Options());
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(Options(), serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(static _ => new RefusingSessionFactory())
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, static (_, _) => new RefusingSessionFactory());
		_ = target.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => domain is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(domain));

		// Assert
		string where = domain is null ? "the default credential domain" : "the credential domain 'lab'";
		Assert.Equal("The recording cannot be applied to " + where + ": its session factory did not take its transport factories from the container.", failure.Message);
	}

	/// <summary>
	/// Verifies the documented limit of the verb: a session factory that the host selects after the verb replaces the registration that the verb replaced, so the transports are no longer recorded, while the feature log still lists the decorator and no finding is made. The limit is
	/// stated in the public remarks of <c>AddRecording</c> (limit 4); this test pins that it is the behaviour and that it is silent.
	/// </summary>
	[Fact]
	public void AddRecording_BeforeUseSessionFactory_IsDroppedByIt_AsDocumented()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options())
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), new StubTransportFactory("ssh"))
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSessionFactory<RefusingSessionFactory>();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory sessions = provider.GetRequiredService<IDeviceSessionFactory>();

		// Assert
		Assert.IsType<RefusingSessionFactory>(sessions);
		Assert.Equal([new FeatureRecord(FeatureSeams.TRANSPORT_DECORATOR, "recording", FeatureAction.Added, FeatureScope.Domain, null, PACKAGE)], Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, finding => finding.Seam == FeatureSeams.TRANSPORT_DECORATOR);
	}

	/// <summary>
	/// Verifies that a session factory that is registered by type after an earlier registration that is a factory is the one that the verb looks at: the later registration wins at resolution and cannot be wrapped, so the verb reports a problem and does not wrap the
	/// earlier registration, which would leave the recording in silence.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_WhenALaterTypeRegistrationWinsTheSessionFactory_ReportsAProblem(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost(Options());
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(Options(), serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory, RefusingSessionFactory>()
			: services.AddKeyedSingleton<IDeviceSessionFactory, RefusingSessionFactory>(domain);
		_ = target.ConfigureDecorators(static decorators => decorators.AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "recording", domain, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
	}

	/// <summary>
	/// Verifies that two sessions leave two recordings that are told apart by their session ids, that the ids are version 7 identifiers made from the clock of the connection (here a fixed fake clock in 2030), and that the file names carry the time of that clock.
	/// </summary>
	[Fact]
	public async Task AddRecording_Sessions_LeaveRecordingsWithDistinctIdsAndTheTimeOfTheClock()
	{
		// Arrange
		ManualTimeProvider time = new(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		_ = await client.SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] files = Directory.GetFiles(RecordingsDirectory, "*.ndjson");
		Guid[] ids = new Guid[files.Length];
		for (int index = 0; index < files.Length; index++)
		{
			ids[index] = (await TranscriptReader.ReadFilesAsync([files[index]], Ct)).Session.SessionId;
		}

		// Assert
		Assert.Equal(2, files.Length);
		Assert.Equal(2, ids.Distinct().Count());
		Assert.All(ids, id => Assert.Equal((7, 2030), (id.Version, YearOfVersion7(id))));
		Assert.All(files, file => Assert.StartsWith("20300102T03", Path.GetFileName(file), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the transport factory that the recorder wraps gets the request and the token of the call as they were given.
	/// </summary>
	[Fact]
	public async Task AddRecording_WrappedFactory_PassesTheRequestAndTheTokenToTheWrappedFactory()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		INetTillerBuilder host = services.AddHost(Options()).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device);
		_ = services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view));
		_ = host.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);
		_ = provider.GetRequiredService<IDeviceSessionFactory>();
		IDeviceTransportFactory wrapped = Assert.Single(seen!.GetServices<IDeviceTransportFactory>());
		using CancellationTokenSource source = new();
		DeviceTransportRequest request = new() { Host = Hosts.DEVICE_HOST, Port = 22, DeviceType = Hosts.TRANSPORT_ONLY, TimeProvider = time };

		// Act
		IDeviceTransport transport = await wrapped.CreateAsync(request, source.Token);
		await transport.DisposeAsync();

		// Assert
		Assert.Same(request, Assert.Single(device.Requests));
		Assert.Equal(source.Token, Assert.Single(device.Tokens));
	}
}
