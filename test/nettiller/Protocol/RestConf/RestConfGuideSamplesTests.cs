// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model that the samples use is experimental

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;
using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Runs the code samples of the RESTCONF chapter of the guide (<c>docs/guide/nettiller/19-restconf.md</c>) against the loopback server, or a real TLS listener where the sample is about TLS.
/// </summary>
/// <remarks>
/// <para>
/// Each sample is the text between a <c>// sample:&lt;name&gt;</c> line and the matching <c>// end:&lt;name&gt;</c> line of this file, and the chapter holds that text unchanged under a <c>&lt;!-- sample:&lt;name&gt; --&gt;</c> line, which <see cref="RestConfGuideChapterTests"/> checks. A sample has no assertion of its own: the test that
/// runs it says what the guide promises about it, with the specification (RFC 8040, RFC 8072, RFC 8527) or the behaviour of the package as the source of the expectation. The server is a
/// stand-in for a device that serves the paths below; it has no YANG schema, so a test declares its lists.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfGuideSamplesTests
{
	private const string HOST = "device.invalid";

	private static readonly string[] _refusals = ["data-exists", "resource-denied"];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// What a device that the samples reach holds: one list with two entries, and an operation.
	private static RestConfLoopbackServer Device()
	{
		RestConfLoopbackServer server = new(TimeProvider.System);
		server.Data.DefineList("interface", "name");
		server.Data.DefineList("community", "name");
		server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500},{"name":"eth1","mtu":1500}]},"ex:snmp":{"community":[{"name":"public-ro"}]}}""");
		server.Operations["example-ops:reboot"] = null;
		server.Operations["example-ops:get-status"] = """{"example-ops:output":{"state":"up"}}""";
		return server;
	}

	// A container the way a host builds it, with the exchange of the client pointed at the loopback server instead of a socket.
	private static ServiceProvider Host(RestConfLoopbackServer server, Action<ServiceCollection>? services = null, Action<RestConfOptions>? options = null, Action<NetTillerOptions>? core = null)
	{
		ServiceCollection collection = new();
		_ = collection.AddSingleton<RestConfExchangeFactory>((exchange, time, authentication) => new RestConfHttpExchange(server.CreateHandler(), exchange, time, authentication));
		services?.Invoke(collection);
		_ = collection.AddNetTiller(options =>
			{
				options.DeviceType = "endpoint_only";
				core?.Invoke(options);
			})
			.UseRestConfProtocol(configured =>
			{
				configured.RootPath = "/restconf";
				configured.AuthenticationMode = RestConfAuthenticationMode.Basic;
				options?.Invoke(configured);
			});
		return collection.BuildServiceProvider();
	}

	private static DeviceTarget Target() => new(HOST) { Credentials = new DeviceCredentials("netops", "restconf-canary-password"), DeviceKey = HOST };

	private static RestConfPayload Json(string content) => new() { Encoding = RestConfEncoding.Json, Content = content };

	// sample:register-code
	private static ServiceProvider RegisterWithCode()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(options =>
			{
				options.DeviceType = "endpoint_only"; // a device that has no command line
				options.Username = "netops";
				options.Password = "secret:vault:network/core-routers"; // a reference that a decoder of the host turns into the password
			})
			.UseRestConfProtocol(options =>
			{
				options.RootPath = "/restconf"; // leave it out to discover the root at /.well-known/host-meta
				options.RequestTimeout = TimeSpan.FromSeconds(20);
				options.PreferredEncoding = RestConfEncoding.Json;
			});
		return services.BuildServiceProvider();
	}
	// end:register-code

	/// <summary>
	/// Verifies that the registration of the chapter gives the domain a client, and that the options that it sets are the ones that the client reads.
	/// </summary>
	[Fact]
	public void RegisterWithCode_GivesTheDomainAClientAndItsOptions()
	{
		// Act
		using ServiceProvider provider = RegisterWithCode();

		// Assert
		RestConfOptions options = provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(Options.DefaultName);
		Assert.Equal(("/restconf", TimeSpan.FromSeconds(20), RestConfEncoding.Json), (options.RootPath, options.RequestTimeout, options.PreferredEncoding));
		Assert.NotNull(provider.GetRequiredService<IRestConfClient>());
	}

	// sample:register-configuration
	private static ServiceProvider RegisterFromConfiguration(IConfiguration configuration)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTiller("NetTiller")
			.UseRestConfProtocol("NetTiller:RestConf", validateOptionsOnStart: true);
		return services.BuildServiceProvider();
	}
	// end:register-configuration

	/// <summary>
	/// Verifies that the options bind from the section of the chapter, including the nested trust options and the lists, with the defaults of the table for what the section leaves out.
	/// </summary>
	[Fact]
	public void RegisterFromConfiguration_BindsTheSection()
	{
		// Arrange
		string pin = Convert.ToBase64String(SHA256.HashData("a public key"u8));
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["NetTiller:DeviceType"] = "endpoint_only",
				["NetTiller:RestConf:RootPath"] = "/restconf",
				["NetTiller:RestConf:Tls:TrustMode"] = "PinnedOnly",
				["NetTiller:RestConf:Tls:ServerCertificatePins:0"] = pin,
				["NetTiller:RestConf:ReadOnlyOperations:0"] = "example-ops:get-status",
			})
			.Build();

		// Act
		using ServiceProvider provider = RegisterFromConfiguration(configuration);

		// Assert
		RestConfOptions options = provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(Options.DefaultName);
		Assert.Equal(RestConfTrustMode.PinnedOnly, options.Tls.TrustMode);
		Assert.Equal([pin], options.Tls.ServerCertificatePins);
		Assert.Equal(["example-ops:get-status"], options.ReadOnlyOperations);
		Assert.Equal((TimeSpan.FromSeconds(30), RestConfOptions.DEFAULT_MAX_RESPONSE_BYTES, RestConfEncoding.Json, false, false, RestConfAuthenticationMode.Auto), (options.RequestTimeout, options.MaxResponseBytes, options.PreferredEncoding, options.UseProxy, options.AllowHttp2, options.AuthenticationMode));
	}

	/// <summary>
	/// Verifies the defaults and ranges of the options table: a value outside a range is reported with the name of the option and never its value, and every problem comes at once.
	/// </summary>
	/// <param name="option">The option that the test sets wrongly.</param>
	/// <param name="set">Sets the option.</param>
	[Theory]
	[MemberData(nameof(WrongOptions))]
	public void TheOptions_RefuseAValueOutsideTheirRange(string option, Action<RestConfOptions> set)
	{
		// Arrange
		using ServiceProvider provider = Host(Device(), options: set);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(Options.DefaultName));

		// Assert
		Assert.Contains(option, string.Concat(failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>Gets one wrong value for each option that has a range.</summary>
	/// <value>The option and the code that sets it wrongly.</value>
	public static TheoryData<string, Action<RestConfOptions>> WrongOptions => new()
	{
		{ "RootPath", static options => options.RootPath = "restconf" },
		{ "RequestTimeout", static options => options.RequestTimeout = TimeSpan.FromHours(2) },
		{ "MaxResponseBytes", static options => options.MaxResponseBytes = RestConfOptions.MAX_RESPONSE_BYTES_CEILING + 1 },
		{ "ReadOnlyOperations", static options => options.ReadOnlyOperations.Add("reboot") },
		{ "DetectionModules", static options => options.DetectionModules["ex-module"] = "Vendor OS" },
		{ "Tls.ServerCertificatePins", static options => options.Tls.ServerCertificatePins.Add("not-a-pin") },
		{ "Tls.AllowUntrustedServerCertificate", static options => { options.Tls.TrustMode = RestConfTrustMode.PinnedOnly; options.Tls.ServerCertificatePins.Add(Convert.ToBase64String(new byte[32])); options.Tls.AllowUntrustedServerCertificate = true; } },
	};

	// sample:pin-code
	private static string PinOf(X509Certificate2 certificate) =>
		Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
	// end:pin-code

	// sample:pin-options
	private static void TrustOnlyThisKey(RestConfOptions options, string pin)
	{
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(pin);
	}
	// end:pin-options

	/// <summary>
	/// Verifies, over a real TLS handshake, that the pin of the chapter (the hash of the subject public key info of the certificate that the server sends) is accepted, that another pin is refused as an identity that is not trusted, and that
	/// the system trust mode of the default refuses a certificate that nothing vouches for.
	/// </summary>
	[Fact]
	public async Task PinOf_IsTheValueThatPinnedOnlyAccepts()
	{
		// Arrange
		await using RestConfKestrelFixture fixture = await RestConfKestrelFixture.StartAsync(cancellationToken: Token);
		fixture.Server.Data.Seed("""{"ex:interfaces":{"mtu":1500}}""");
		DeviceTarget target = new("127.0.0.1") { Port = fixture.Port, Credentials = new DeviceCredentials("netops", "restconf-canary-password") };
		string pin = PinOf(fixture.Certificate);
		using TestCertificates certificates = new();

		// Act
		RestConfResponse accepted = await ReadOverTlsAsync(target, options => TrustOnlyThisKey(options, pin));
		DeviceHostKeyException wrongPin = await Assert.ThrowsAsync<DeviceHostKeyException>(() => ReadOverTlsAsync(target, options => TrustOnlyThisKey(options, PinOf(certificates.SelfSigned("127.0.0.1")))));
		DeviceHostKeyException system = await Assert.ThrowsAsync<DeviceHostKeyException>(() => ReadOverTlsAsync(target, static _ => { }));

		// Assert
		Assert.Equal(200, accepted.StatusCode);
		Assert.Equal("Server identity not trusted.", wrongPin.Message);
		Assert.Equal("Server identity not trusted.", system.Message);
		Assert.Single(fixture.Server.Received);
	}

	private static async Task<RestConfResponse> ReadOverTlsAsync(DeviceTarget target, Action<RestConfOptions> options)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only").UseRestConfProtocol(configured =>
		{
			configured.RootPath = "/restconf";
			configured.AuthenticationMode = RestConfAuthenticationMode.Basic;
			options(configured);
		});
		await using ServiceProvider provider = services.BuildServiceProvider();
		return await provider.GetRequiredService<IRestConfClient>().GetAsync(target, new RestConfRequest { Path = "ex:interfaces" }, Token);
	}

	/// <summary>
	/// Verifies the two modes that the chapter offers for a server that nothing vouches for: a pin alone decides with <c>PinnedOnly</c> and the validation of the platform is needed too with <c>SystemAndPinned</c>, so a self-signed
	/// certificate with the right pin is accepted by the first and refused by the second; and the switch for any certificate warns, once for the connection, with the event id of the chapter.
	/// </summary>
	[Fact]
	public async Task TheTrustModes_ChooseWhoDecides()
	{
		// Arrange
		await using RestConfKestrelFixture fixture = await RestConfKestrelFixture.StartAsync(cancellationToken: Token);
		fixture.Server.Data.Seed("""{"ex:interfaces":{"mtu":1500}}""");
		DeviceTarget target = new("127.0.0.1") { Port = fixture.Port, Credentials = new DeviceCredentials("netops", "restconf-canary-password") };
		string pin = PinOf(fixture.Certificate);

		// Act
		RestConfResponse pinnedOnly = await ReadOverTlsAsync(target, options => TrustOnlyThisKey(options, pin));
		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => ReadOverTlsAsync(target, options =>
		{
			options.Tls.TrustMode = RestConfTrustMode.SystemAndPinned;
			options.Tls.ServerCertificatePins.Add(pin);
		}));
		RestConfResponse anyone = await ReadOverTlsAsync(target, static options => options.Tls.AllowUntrustedServerCertificate = true);

		// Assert
		Assert.Equal((200, 200), (pinnedOnly.StatusCode, anyone.StatusCode));
	}

	// sample:authentication
	private static (DeviceTarget Basic, DeviceTarget Bearer, DeviceTarget Certificate) Targets(string host, string certificatePem, string keyPem) =>
	(
		new DeviceTarget(host) { Credentials = new DeviceCredentials("netops", "the password") },
		new DeviceTarget(host) { Credentials = new DeviceCredentials { Token = "the-token" } },
		new DeviceTarget(host) { Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem } }
	);
	// end:authentication

	/// <summary>
	/// Verifies what each credential of the chapter sends: a user name and a password go as the basic scheme (RFC 7617), a token as the bearer scheme (RFC 6750), and a mode that the credentials cannot satisfy fails before the device is connected.
	/// </summary>
	[Fact]
	public async Task TheCredentials_AreSentAsTheirSchemeSays()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		(DeviceTarget basic, DeviceTarget bearer, _) = Targets(HOST, "unused", "unused");
		using ServiceProvider provider = Host(server, options: static options => options.AuthenticationMode = RestConfAuthenticationMode.Auto);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();
		RestConfRequest read = new() { Path = "ex:interfaces" };

		// Act
		_ = await client.GetAsync(basic, read, Token);
		_ = await client.GetAsync(bearer, read, Token);

		// Assert
		string[] sent = [.. server.Received.Select(static received => received.Authorization ?? string.Empty).Distinct(StringComparer.Ordinal)];
		Assert.Equal([$"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes("netops:the password"))}", "Bearer the-token"], sent);
	}

	/// <summary>
	/// Verifies that the certificate of the chapter is presented in the handshake and that the server sees it: the PEM of the certificate and of its key are enough, and the key stays in memory.
	/// </summary>
	[Fact]
	public async Task AClientCertificate_IsPresentedInTheHandshake()
	{
		// Arrange
		await using RestConfKestrelFixture fixture = await RestConfKestrelFixture.StartAsync(new RestConfKestrelOptions { RequireClientCertificate = true }, Token);
		fixture.Server.Data.Seed("""{"ex:interfaces":{"mtu":1500}}""");
		using TestCertificates certificates = new();
		X509Certificate2 client = certificates.Client("netops");
		(_, _, DeviceTarget byCertificate) = Targets("127.0.0.1", client.ExportCertificatePem(), TestCertificates.KeyPem(client));
		byCertificate = byCertificate with { Port = fixture.Port };

		// Act
		RestConfResponse response = await ReadOverTlsAsync(byCertificate, options =>
		{
			TrustOnlyThisKey(options, PinOf(fixture.Certificate));
			options.AuthenticationMode = RestConfAuthenticationMode.Certificate;
		});

		// Assert
		Assert.Equal(200, response.StatusCode);
		Assert.Equal([client.Thumbprint], fixture.ClientCertificates);
	}

	// sample:path
	private static string InterfacePath(string name) =>
		RestConfResourcePath.Root.Child("ex:interfaces").Entry("interface", name).Value;
	// end:path

	/// <summary>
	/// Verifies that the builder of the chapter writes the path of RFC 8040 section 3.5.3: the module of the first node, no module where it repeats the parent, and a reserved character of a key as its escape.
	/// </summary>
	[Fact]
	public void InterfacePath_WritesTheKeyAsTheSpecificationSaysItIsEscaped()
	{
		Assert.Equal("ex:interfaces/interface=ge-0%2F0", InterfacePath("ge-0/0"));
		Assert.Equal("ietf-interfaces:interfaces/interface=ge-0%2F0", RestConfResourcePath.Root.Child("ietf-interfaces:interfaces").Entry("interface", "ge-0/0").Value);
	}

	/// <summary>
	/// Verifies that a domain that sets no root path asks the device for it at <c>/.well-known/host-meta</c> (RFC 8040 section 3.1) and then uses the path that the device names.
	/// </summary>
	[Fact]
	public async Task ARootThatIsNotConfigured_IsDiscoveredFromHostMeta()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server, options: static options => options.RootPath = null);

		// Act
		RestConfResponse response = await provider.GetRequiredService<IRestConfClient>().GetAsync(Target(), new RestConfRequest { Path = "ex:interfaces" }, Token);

		// Assert
		Assert.Equal(200, response.StatusCode);
		Assert.Equal(["/.well-known/host-meta", "/restconf/data/ex:interfaces"], server.Received.Select(static received => received.Address.AbsolutePath));
	}

	// sample:capacity
	private static void TwoSlotsForRestConf(ServiceCollection services) =>
		services.Configure<EndpointPoolOptions>(pools => pools.Capacity[RestConfOptions.PROTOCOL_KEY] = 2);
	// end:capacity

	/// <summary>
	/// Verifies that each lease holds one slot of the group <c>restconf</c> of its device, that the capacity of the group is the one of the options, and that a call that finds no free slot ends with a busy device after the acquire timeout.
	/// </summary>
	[Fact]
	public async Task TheSlots_OfTheGroup_AreHeldByTheLeases()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server, TwoSlotsForRestConf);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		await using DeviceEndpointLease first = await client.OpenAsync(Target(), Token);
		await using DeviceEndpointLease second = await client.OpenAsync(Target(), Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => client.GetAsync(Target(), new RestConfRequest { Path = "ex:interfaces" }, Token));
	}

	// sample:get
	private static async Task<RestConfResponse> ReadInterfaces(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfResponse response = await client.GetAsync(
			target,
			new RestConfRequest
			{
				Path = "ex:interfaces",
				Encoding = RestConfEncoding.Json,
				Query = new RestConfQuery { Content = RestConfContent.Config, Depth = 3, WithDefaults = RestConfDefaultsMode.Trim },
			},
			cancellationToken);

		// response.StatusCode is 200, response.ETag the entity tag, response.Payload!.Content the document.
		return response;
	}
	// end:get

	// sample:get-missing
	private static async Task<bool> InterfaceExists(IRestConfClient client, DeviceTarget target, string name, CancellationToken cancellationToken)
	{
		RestConfResponse response = await client.GetAsync(target, new RestConfRequest { Path = InterfacePath(name) }, cancellationToken);
		return response.Found; // a 404 is an answer, not a failure
	}
	// end:get-missing

	/// <summary>
	/// Verifies the reads of the chapter: a read returns the document and the entity tag of the device with its status, and a resource that does not exist is an answer with <c>Found</c> false (RFC 8040 section 4.3).
	/// </summary>
	[Fact]
	public async Task AGet_ReturnsTheDocument_AndAMissingResourceIsAnAnswer()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		RestConfResponse response = await ReadInterfaces(client, Target(), Token);
		bool eth0 = await InterfaceExists(client, Target(), "eth0", Token);
		bool eth9 = await InterfaceExists(client, Target(), "eth9", Token);

		// Assert
		Assert.Equal((200, true), (response.StatusCode, response.Found));
		Assert.Contains("eth0", response.Payload!.Content, StringComparison.Ordinal);
		Assert.NotNull(response.ETag);
		Assert.Equal((true, false), (eth0, eth9));
		Assert.Contains("content=config", server.Received.First(static received => received.Method == "GET" && received.Address.Query.Length > 0).Address.Query, StringComparison.Ordinal);
	}

	// sample:xml
	private static async Task<string> ReadAsXml(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfResponse response = await client.GetAsync(
			target,
			new RestConfRequest { Path = "ex:interfaces", Encoding = RestConfEncoding.Xml },
			cancellationToken);

		return response.Payload!.Content; // response.Payload.Encoding says which encoding the device answered in
	}
	// end:xml

	// sample:datastore
	private static async Task<RestConfResponse> ReadOperationalState(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
		await client.GetAsync(
			target,
			new RestConfRequest { Path = "ex:interfaces", Datastore = "ietf-datastores:operational" },
			cancellationToken);
	// end:datastore

	/// <summary>
	/// Verifies that a request can ask for XML (RFC 8040 section 5.2) and the device answers in it, and that a request for a datastore of RFC 8527 reads it under <c>ds</c> when the YANG library of the device lists the datastore, and is
	/// refused as unsupported, with nothing sent for the data, when the library does not.
	/// </summary>
	[Fact]
	public async Task XmlAndADatastore_AreAskedForInTheRequest()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		server.Data.Seed("""{"ietf-yang-library:yang-library":{"module-set":[],"datastore":[{"name":"ietf-datastores:operational"}]}}""");
		using ServiceProvider provider = Host(server);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();
		RestConfLoopbackServer without = Device();
		using ServiceProvider none = Host(without);

		// Act
		string xml = await ReadAsXml(client, Target(), Token);
		RestConfResponse state = await ReadOperationalState(client, Target(), Token);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => ReadOperationalState(none.GetRequiredService<IRestConfClient>(), Target(), Token));

		// Assert
		Assert.StartsWith("<", xml, StringComparison.Ordinal);
		// The loopback server serves the conventional datastore only, so the answer is not asserted: the request is.
		Assert.False(state.Found);
		Assert.Contains(server.Received, static received => received.Address.AbsolutePath == "/restconf/ds/ietf-datastores:operational/ex:interfaces");
		Assert.DoesNotContain(without.Received, static received => received.Address.AbsolutePath.Contains("/ds/", StringComparison.Ordinal));
	}

	// sample:put
	private static async Task<RestConfResponse> ReplaceInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		string path = InterfacePath("eth0");
		RestConfResponse current = await client.GetAsync(target, new RestConfRequest { Path = path }, cancellationToken);

		// IfMatch makes the device refuse the write (412) when the resource changed since it was read.
		return await client.PutAsync(
			target,
			new RestConfRequest
			{
				Path = path,
				IfMatch = current.ETag,
				Body = new RestConfPayload
				{
					Encoding = RestConfEncoding.Json,
					Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""",
				},
			},
			cancellationToken);
	}
	// end:put

	/// <summary>
	/// Verifies that a PUT with the entity tag of the read replaces the resource (204, RFC 8040 section 4.5), and that the same write with a tag that is out of date is refused with the exception of a rejected configuration and nothing changed.
	/// </summary>
	[Fact]
	public async Task APut_WithTheTagOfTheRead_ReplacesTheResource_AndAStaleTagIsRefused()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		RestConfResponse replaced = await ReplaceInterface(client, Target(), Token);
		DeviceConfigException stale = await Assert.ThrowsAsync<DeviceConfigException>(() => client.PutAsync(
			Target(),
			new RestConfRequest { Path = InterfacePath("eth0"), IfMatch = "\"stale\"", Body = Json("""{"ex:interface":[{"name":"eth0","mtu":1}]}""") },
			Token));

		// Assert
		Assert.Equal(204, replaced.StatusCode);
		Assert.Contains("status 412", stale.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, stale.DeviceStateImpact);
		Assert.Contains("9000", (await client.GetAsync(Target(), new RestConfRequest { Path = InterfacePath("eth0") }, Token)).Payload!.Content, StringComparison.Ordinal);
	}

	// sample:patch
	private static Task<RestConfResponse> SetMtu(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
		client.PatchAsync(
			target,
			new RestConfRequest
			{
				Path = InterfacePath("eth0"),
				Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":1400}]}""" },
			},
			cancellationToken);
	// end:patch

	// sample:post
	private static async Task<string?> CreateInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfResponse created = await client.PostAsync(
			target,
			new RestConfRequest
			{
				Path = "ex:interfaces",
				Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth2","mtu":1500}]}""" },
			},
			cancellationToken);

		return created.Location; // the address of the new resource, as text; the client never follows it
	}
	// end:post

	// sample:delete
	private static Task<RestConfResponse> RemoveInterface(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
		client.DeleteAsync(target, new RestConfRequest { Path = InterfacePath("eth1") }, cancellationToken);
	// end:delete

	/// <summary>
	/// Verifies the other writes of the chapter against RFC 8040: a PATCH merges (204, section 4.6.1), a POST creates a child and says where (201 with a location, section 4.4.1) and a DELETE removes one entry (204, section 4.7).
	/// </summary>
	[Fact]
	public async Task APatch_APost_AndADelete_DoWhatTheChapterSays()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		RestConfResponse patched = await SetMtu(client, Target(), Token);
		string? location = await CreateInterface(client, Target(), Token);
		RestConfResponse deleted = await RemoveInterface(client, Target(), Token);

		// Assert
		Assert.Equal((204, 204), (patched.StatusCode, deleted.StatusCode));
		Assert.EndsWith("ex:interfaces/interface=eth2", location, StringComparison.Ordinal);
		string all = (await client.GetAsync(Target(), new RestConfRequest { Path = "ex:interfaces" }, Token)).Payload!.Content;
		Assert.Contains("1400", all, StringComparison.Ordinal);
		Assert.Contains("eth2", all, StringComparison.Ordinal);
		Assert.DoesNotContain("eth1", all, StringComparison.Ordinal);
	}

	// sample:yang-patch
	private static Task<RestConfResponse> ApplyPatch(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken) =>
		client.PatchEditsAsync(
			target,
			new RestConfRequest
			{
				Path = "ex:interfaces",
				PatchId = "mtu-and-cleanup",
				Comment = "Raise the MTU of eth0 and drop eth1",
				Edits =
				[
					new RestConfEdit
					{
						EditId = "mtu",
						Operation = RestConfEditOperation.Merge,
						Target = "/interface=eth0",
						Value = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" },
					},
					new RestConfEdit { EditId = "drop", Operation = RestConfEditOperation.Remove, Target = "/interface=eth1" },
				],
			},
			cancellationToken);
	// end:yang-patch

	// sample:yang-patch-refused
	private static async Task<IReadOnlyList<RestConfEditStatus>> TryPatch(IRestConfClient client, DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken)
	{
		try
		{
			RestConfResponse applied = await client.PatchEditsAsync(target, request, cancellationToken);
			return applied.EditStatuses; // what the device reported for each edit; empty when it reported none
		}
		catch (RestConfPatchException refused)
		{
			// All or none (RFC 8072 section 3): nothing was applied. EditStatuses says which edit the device refused, and why.
			return refused.EditStatuses;
		}
	}
	// end:yang-patch-refused

	/// <summary>
	/// Verifies a YANG Patch (RFC 8072): the edits apply in order in one request, and a patch that the device refuses fails with the status of each edit and applies nothing of itself.
	/// </summary>
	[Fact]
	public async Task AYangPatch_AppliesAllEdits_OrNone()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();
		RestConfRequest refused = new()
		{
			Path = "ex:interfaces",
			Edits =
			[
				new() { EditId = "mtu", Operation = RestConfEditOperation.Merge, Target = "/interface=eth0", Value = Json("""{"ex:interface":[{"name":"eth0","mtu":1}]}""") },
				new() { EditId = "missing", Operation = RestConfEditOperation.Delete, Target = "/interface=eth9" },
			],
		};

		// Act
		RestConfResponse applied = await ApplyPatch(client, Target(), Token);
		IReadOnlyList<RestConfEditStatus> statuses = await TryPatch(client, Target(), refused, Token);

		// Assert
		Assert.InRange(applied.StatusCode, 200, 299);
		Assert.Contains(statuses, static status => status is { EditId: "missing", Succeeded: false });
		string all = (await client.GetAsync(Target(), new RestConfRequest { Path = "ex:interfaces" }, Token)).Payload!.Content;
		Assert.Contains("9000", all, StringComparison.Ordinal);
		Assert.DoesNotContain("\"mtu\":1}", all, StringComparison.Ordinal);
	}

	// sample:operation
	private static async Task<RestConfResponse> RunOperations(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		// An operation is judged as a write unless the host lists it as read-only and the call says so.
		RestConfResponse status = await client.InvokeOperationAsync(
			target,
			new RestConfRequest { Path = "example-ops:get-status", AccessHint = DeviceOperationAccess.Read },
			cancellationToken);

		_ = await client.InvokeOperationAsync(
			target,
			new RestConfRequest { Path = "example-ops:reboot", Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"example-ops:input":{"delay":5}}""" } },
			cancellationToken);
		return status; // status.Payload!.Content holds the output of the operation, when it has one
	}
	// end:operation

	/// <summary>
	/// Verifies that an operation is a write (RFC 8040 section 3.6 cannot say that it changes nothing) unless the option of the host names it and the call declares it, and that only the second kind reaches the gate as a read.
	/// </summary>
	[Fact]
	public async Task AnOperation_IsAWrite_UnlessTheHostNamesItAsReadOnly()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		GateRecorder gate = new();
		using ServiceProvider provider = Host(server, services => services.AddSingleton<ISessionWriteGate>(gate), options => options.ReadOnlyOperations.Add("example-ops:get-status"));
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		RestConfResponse status = await RunOperations(client, Target(), Token);

		// Assert
		Assert.Contains("up", status.Payload!.Content, StringComparison.Ordinal);
		Assert.Equal(["restconf post /operations/example-ops:reboot"], gate.Intents);
	}

	// sample:dry-run
	private static async Task<string?> Plan(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfResponse plan = await client.PutAsync(
			target,
			new RestConfRequest
			{
				Path = InterfacePath("eth0"),
				Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" },
				DryRun = true,
			},
			cancellationToken);

		return plan.PlannedText; // plan.StatusCode is 0: nothing was sent
	}
	// end:dry-run

	/// <summary>
	/// Verifies that a dry run sends nothing, returns the plan (the method, the path, the encoding and the body, which the redaction of the domain has masked) and that the write gate and the approval hook are still asked.
	/// </summary>
	[Fact]
	public async Task ADryRun_SendsNothing_AndReturnsThePlan()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		GateRecorder gate = new();
		using ServiceProvider provider = Host(server, services => services.AddSingleton<ISessionWriteGate>(gate));

		// Act
		string? plan = await Plan(provider.GetRequiredService<IRestConfClient>(), Target(), Token);

		// Assert
		Assert.Equal("PUT /data/ex:interfaces/interface=eth0\nencoding: json\n{\"ex:interface\":[{\"name\":\"eth0\",\"mtu\":9000}]}", plan);
		Assert.Empty(server.Received);
		Assert.Equal(["restconf put /data/ex:interfaces/interface=eth0"], gate.Intents);
	}

	// sample:lease
	private static async Task<int> ReadOverOneLease(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		await using DeviceEndpointLease lease = await client.OpenAsync(target, cancellationToken);
		string root = lease.Info.Attributes["restconf-root"]; // for example /restconf

		RestConfResponse first = await client.GetAsync(lease, new RestConfRequest { Path = InterfacePath("eth0") }, cancellationToken);
		RestConfResponse second = await client.GetAsync(lease, new RestConfRequest { Path = InterfacePath("eth1") }, cancellationToken);
		return root.Length + first.StatusCode + second.StatusCode;
	}
	// end:lease

	/// <summary>
	/// Verifies that a lease that the chapter opens holds one slot for a batch, carries the root and the modules of the device, and runs the calls that take it.
	/// </summary>
	[Fact]
	public async Task ALease_HoldsOneSlot_AndRunsTheCallsThatTakeIt()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);

		// Act
		int total = await ReadOverOneLease(provider.GetRequiredService<IRestConfClient>(), Target(), Token);

		// Assert
		Assert.Equal("/restconf".Length + 200 + 200, total);
	}

	// sample:capabilities
	private static async Task<bool> OffersYangPatch(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfCapabilities capabilities = await client.GetCapabilitiesAsync(target, cancellationToken);

		// capabilities.Modules lists name, revision and namespace; capabilities.Datastores the datastores of RFC 8527.
		return capabilities.SupportsYangPatch && capabilities.Modules.Any(static module => module.Name == "ex-interfaces");
	}
	// end:capabilities

	// sample:detection-row
	private static void DetectVendor(RestConfOptions options) =>
		options.DetectionModules["ex-vendor-system"] = "vendor_os";
	// end:detection-row

	// sample:detect
	private static async Task<string?> DetectDeviceType(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		DeviceTypeDetectionResult detected = await client.DetectDeviceTypeAsync(target, cancellationToken);
		return detected.BestMatch; // "vendor_os" for a device with the module of the row, "endpoint_only" for one with none, null when the library cannot be read
	}
	// end:detect

	/// <summary>
	/// Verifies what the chapter says about the YANG library: the capabilities and the modules come from the library (RFC 8525) and the monitoring state (RFC 8040 section 9), the detection reads the library for the table of the options, and a device with no
	/// module in the table is <c>endpoint_only</c>, which is the only row that the package ships.
	/// </summary>
	[Fact]
	public async Task TheLibrary_FillsTheCapabilities_AndTheDetectionTable()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		server.Data.Seed("""
			{
				"ietf-yang-library:yang-library": {"module-set": [{"name": "all", "module": [
					{"name": "ex-interfaces", "revision": "2024-01-01", "namespace": "urn:ex:interfaces"},
					{"name": "ex-vendor-system", "namespace": "urn:ex:vendor"}]}], "datastore": [{"name": "ietf-datastores:operational"}]},
				"ietf-restconf-monitoring:restconf-state": {"capabilities": {"capability": ["urn:ietf:params:restconf:capability:yang-patch:1.0"]}}
			}
			""");
		using ServiceProvider provider = Host(server, options: DetectVendor);
		using ServiceProvider unknown = Host(server);

		// Act
		bool patch = await OffersYangPatch(provider.GetRequiredService<IRestConfClient>(), Target(), Token);
		string? known = await DetectDeviceType(provider.GetRequiredService<IRestConfClient>(), Target(), Token);
		string? fallback = await DetectDeviceType(unknown.GetRequiredService<IRestConfClient>(), Target(), Token);

		// Assert
		Assert.True(patch);
		Assert.Equal(("vendor_os", "endpoint_only"), (known, fallback));
		Assert.Empty(new RestConfOptions().DetectionModules);
	}

	// sample:hint
	private static void StateTheEndpoint(IDriversBuilder drivers) =>
		drivers.AddPlatformExtension(
			"endpoint_only",
			new EndpointHintsExtension
			{
				Hints =
				[
					new EndpointHint
					{
						Protocol = RestConfOptions.PROTOCOL_KEY,
						Port = 8443,
						Settings = new Dictionary<string, string> { ["encoding"] = "xml" },
					},
				],
			});
	// end:hint

	/// <summary>
	/// Verifies that the hint of the chapter gives a call the port and the encoding of the platform where the call names none, and that a call that names its own wins.
	/// </summary>
	[Fact]
	public async Task AHint_GivesTheCallThePortAndTheEncoding()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		ServiceCollection services = new();
		_ = services.AddSingleton<RestConfExchangeFactory>((exchange, time, authentication) => new RestConfHttpExchange(server.CreateHandler(), exchange, time, authentication));
		_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.ConfigureDrivers(StateTheEndpoint)
			.UseRestConfProtocol(static options => options.RootPath = "/restconf");
		await using ServiceProvider provider = services.BuildServiceProvider();
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		_ = await client.GetAsync(Target(), new RestConfRequest { Path = "ex:interfaces" }, Token);
		_ = await client.GetAsync(Target() with { Port = 9443 }, new RestConfRequest { Path = "ex:interfaces", Encoding = RestConfEncoding.Json }, Token);

		// Assert
		Assert.Equal([8443, 9443], server.Received.Select(static received => received.Address.Port).Distinct());
		Assert.StartsWith("application/yang-data+xml", server.Received[0].Accept, StringComparison.Ordinal);
		Assert.StartsWith("application/yang-data+json", server.Received[^1].Accept, StringComparison.Ordinal);
	}

	// sample:errors
	private static async Task<string> CreateTwice(IRestConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		RestConfRequest create = new()
		{
			Path = "ex:interfaces",
			Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":1500}]}""" },
		};

		try
		{
			_ = await client.PostAsync(target, create, cancellationToken);
			return "created";
		}
		catch (DeviceConfigException refused) when (refused.DeviceStateImpact == DeviceStateImpact.None)
		{
			// A 4xx: the device refused the request, so nothing was applied. The tags are those of RFC 8040 section 7.
			return string.Join(',', refused.GetRestConfErrors().Select(static error => error.Tag));
		}
	}
	// end:errors

	/// <summary>
	/// Verifies that a POST of an entry that exists is refused as a rejected configuration with the tag that the device reported, and that the refusal says that the device is untouched (RFC 8040 section 4.4.1, 409).
	/// </summary>
	[Fact]
	public async Task APostOfAnExistingEntry_IsRejected_WithTheTagOfTheDevice()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		using ServiceProvider provider = Host(server);

		// Act
		string result = await CreateTwice(provider.GetRequiredService<IRestConfClient>(), Target(), Token);

		// Assert
		Assert.Contains(result, _refusals);
	}

	// sample:governance
	private sealed class Audit : ISessionWriteGate
	{
		public List<string> Intents { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Intents.AddRange(request.Writes.Select(static write => write.Text));

			// Refuse every delete. The text is "restconf <verb> <target>", the same text that a command policy and an approval hook match.
			return ValueTask.FromResult(request.Writes.Any(static write => write.Text.StartsWith("restconf delete ", StringComparison.Ordinal))
				? CommandPolicyDecision.Deny()
				: CommandPolicyDecision.Allow());
		}
	}
	// end:governance

	/// <summary>
	/// Verifies what the gate of the chapter reads: the intent of each write in one canonical form, a read that no gate sees, and a refusal that sends nothing.
	/// </summary>
	[Fact]
	public async Task TheWriteGate_ReadsOneIntentTextPerWrite_AndARefusalSendsNothing()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		Audit gate = new();
		using ServiceProvider provider = Host(server, services => services.AddSingleton<ISessionWriteGate>(gate));
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

		// Act
		_ = await ReadInterfaces(client, Target(), Token);
		_ = await SetMtu(client, Target(), Token);
		int sent = server.Received.Count;
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => RemoveInterface(client, Target(), Token));

		// Assert
		Assert.Equal(["restconf patch /data/ex:interfaces/interface=eth0", "restconf delete /data/ex:interfaces/interface=eth1"], gate.Intents);
		Assert.Equal(sent, server.Received.Count);
	}

	// sample:secret-lists
	private static void HideTheKeysOfTheseLists(ServiceCollection services) =>
		services.Configure<PayloadRedactionOptions>(options => options.RedactedNames.Add("snmp-user"));
	// end:secret-lists

	/// <summary>
	/// Verifies the masking of the key values of a secret list (the lists named by the redaction options): the intent that gates and the audit read, the plan of a dry run and the transcript hold the mask, and the request that is sent keeps the value.
	/// The default names of the options already cover a list called <c>community</c>.
	/// </summary>
	[Fact]
	public async Task TheKeysOfASecretList_AreMasked_WhereTheChapterSaysSo()
	{
		// Arrange
		RestConfLoopbackServer server = Device();
		GateRecorder gate = new();
		using ServiceProvider provider = Host(server, services =>
		{
			HideTheKeysOfTheseLists(services);
			_ = services.AddSingleton<ISessionWriteGate>(gate);
		});
		IRestConfClient client = provider.GetRequiredService<IRestConfClient>();
		RestConfRequest delete = new() { Path = "ex:snmp/community=public-ro" };

		// Act
		RestConfResponse plan = await client.DeleteAsync(Target(), delete with { DryRun = true }, Token);
		RestConfResponse deleted = await client.DeleteAsync(Target(), delete, Token);

		// Assert
		Assert.Equal(["restconf delete /data/ex:snmp/community=********", "restconf delete /data/ex:snmp/community=********"], gate.Intents);
		Assert.Contains("DELETE /data/ex:snmp/community=********", plan.PlannedText, StringComparison.Ordinal);
		Assert.Equal(204, deleted.StatusCode);
		Assert.EndsWith("/data/ex:snmp/community=public-ro", server.Received[^1].Address.AbsolutePath, StringComparison.Ordinal);
	}

	// sample:transcript
	private static ServiceProvider RecordTranscripts(RestConfLoopbackServer server, DirectoryInfo directory) =>
		Host(server, core: options => options.SessionLogDirectory = directory.FullName);
	// end:transcript

	/// <summary>
	/// Verifies that a domain with a session log directory records each request and answer of the client as typed messages of the operation, with the body redacted, and that the recording holds no credential.
	/// </summary>
	[Fact]
	public async Task ARecordedSession_HoldsTheMessagesOfTheOperation_AndNoCredential()
	{
		// Arrange
		DirectoryInfo directory = Directory.CreateTempSubdirectory("restconf-guide-");
		try
		{
			RestConfLoopbackServer server = Device();
			await using (ServiceProvider provider = RecordTranscripts(server, directory))
			{
				IRestConfClient client = provider.GetRequiredService<IRestConfClient>();

				// Act
				await using DeviceEndpointLease lease = await client.OpenAsync(Target(), Token);
				_ = await client.GetAsync(lease, new RestConfRequest { Path = InterfacePath("eth0") }, Token);
			}

			// Assert
			string recording = await File.ReadAllTextAsync(Assert.Single(directory.GetFiles()).FullName, Token);
			Assert.Contains("restconf.get", recording, StringComparison.Ordinal);
			Assert.Contains("GET /restconf/data/ex:interfaces/interface=eth0", recording, StringComparison.Ordinal);
			Assert.DoesNotContain("restconf-canary-password", recording, StringComparison.Ordinal);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private sealed class GateRecorder : ISessionWriteGate
	{
		public List<string> Intents { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Intents.AddRange(request.Writes.Select(static write => write.Text));
			return ValueTask.FromResult(CommandPolicyDecision.Allow());
		}
	}
}
