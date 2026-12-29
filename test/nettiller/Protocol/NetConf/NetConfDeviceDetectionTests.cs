// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;
using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The device type from what a device says about itself: the module capabilities of its hello (RFC 6020 section 5.6.4) and, where it advertises one, its YANG library (RFC 8525, or RFC 7895 for the older form), looked up
/// in the table of the host. A device that names no module is unknown.
/// </summary>
public sealed class NetConfDeviceDetectionTests
{
	private const string LIBRARY_1_1 = "yang-library:1.1?revision=2019-01-04&content-id=1";

	private const string LIBRARY_1_0 = "yang-library:1.0?revision=2016-06-21&module-set-id=1";

	private const string LIBRARY_NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-yang-library";

	private static readonly string[] _base = ["base:1.0", "base:1.1"];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static DeviceTarget Target { get; } = new("device.invalid") { Credentials = new("netops") { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" } };

	// A module advertised in the hello; the loopback server puts its capability prefix in front, which the module parameter does not care about.
	private static string Module(string name) => $"example:1.0?module={name}&revision=2020-01-01";

	private static string Library(params string[] modules) =>
		$"<yang-library xmlns=\"{LIBRARY_NAMESPACE}\"><module-set><name>all</name>"
		+ string.Concat(modules.Select(static module => $"<module><name>{module}</name><namespace>urn:example:{module}</namespace></module>"))
		+ "<import-only-module><name>imported-module</name><revision/></import-only-module></module-set></yang-library>";

	private static ServiceProvider Provider(INetConfConnector connector, ListLoggerProvider? log = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(connector);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(static options =>
		{
			options.MaxMessageBytes = 64 * 1024;
			options.DetectionModules["acme-system"] = "acme_os";
			options.DetectionModules["acme-routing"] = "acme_os";
			options.DetectionModules["other-system"] = "other_os";
			options.DetectionModules["imported-module"] = "imported_os";
		});
		if (log is not null)
		{
			_ = services.AddLogging(log);
		}

		return services.BuildServiceProvider();
	}

	private static async Task<DeviceTypeDetectionResult> DetectAsync(NetConfLoopbackConnector connector)
	{
		await using ServiceProvider provider = Provider(connector);
		return await provider.GetRequiredService<INetConfClient>().DetectDeviceTypeAsync(Target, Token);
	}

	private static string[] Requests(NetConfLoopbackConnector connector) => [.. connector.Server.Log.Where(static entry => entry.FromClient).Select(static entry => entry.Text).Where(static text => text.Contains("<rpc", StringComparison.Ordinal))];

	[Fact]
	public void TheShippedTable_IsEmpty() => Assert.Empty(new NetConfOptions().DetectionModules);

	[Theory]
	[InlineData(" ", "acme_os")]
	[InlineData("acme-system", "Acme OS")]
	public void ARowThatIsNoModuleAndDeviceType_IsRefused(string module, string deviceType)
	{
		NetConfOptions options = new();
		options.DetectionModules[module] = deviceType;

		ValidateOptionsResult result = new NetConfOptionsValidator().Validate(name: null, options);

		Assert.Contains("DetectionModules", result.FailureMessage, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AModuleOfTheHello_GivesTheType_WithoutAnyRequestForALibrary()
	{
		await using NetConfLoopbackConnector connector = new([.. _base, Module("acme-system")]);

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Equal("acme_os", result.BestMatch);
		Assert.DoesNotContain(Requests(connector), static request => request.Contains("yang-library", StringComparison.Ordinal));
	}

	[Fact]
	public async Task TheTypeWithMoreModules_ComesFirst()
	{
		await using NetConfLoopbackConnector connector = new([.. _base, Module("other-system"), Module("acme-system"), Module("acme-routing")]);

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Equal(["acme_os", "other_os"], result.Candidates.Select(static match => match.DeviceType));
		Assert.Equal("acme_os", result.BestMatch);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnAdvertisedLibrary_IsRead_AndItsImportOnlyModulesDoNotCount(bool nmda)
	{
		await using NetConfLoopbackConnector connector = new([.. _base, nmda ? LIBRARY_1_1 : LIBRARY_1_0]);
		connector.Server.Datastores.Load(
			"state",
			nmda
				? Library("acme-system")
				: $"<modules-state xmlns=\"{LIBRARY_NAMESPACE}\"><module><name>acme-system</name><conformance-type>implement</conformance-type></module>"
					+ "<module><name>imported-module</name><conformance-type>import</conformance-type></module></modules-state>");

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Equal("acme_os", Assert.Single(result.Candidates).DeviceType);
		Assert.Single(Requests(connector), static request => request.Contains(LIBRARY_NAMESPACE, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ModulesThatTheTableDoesNotName_AreEndpointOnly()
	{
		await using NetConfLoopbackConnector connector = new([.. _base, Module("unheard-of")]);

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Equal("endpoint_only", result.BestMatch);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ADeviceThatNamesNoModule_IsUnknown(bool emptyLibrary)
	{
		await using NetConfLoopbackConnector connector = emptyLibrary ? new([.. _base, LIBRARY_1_1]) : new();

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Null(result.BestMatch);
		Assert.Empty(result.Candidates);
	}

	[Fact]
	public async Task ALibraryThatTheDeviceRefuses_LeavesTheModulesOfTheHello()
	{
		await using NetConfLoopbackConnector connector = new([.. _base, LIBRARY_1_1, Module("other-system")]);
		connector.Server.SetReply(
			"get",
			"<rpc-error xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><error-type>protocol</error-type><error-tag>access-denied</error-tag><error-severity>error</error-severity></rpc-error>");

		DeviceTypeDetectionResult result = await DetectAsync(connector);

		Assert.Equal("other_os", result.BestMatch);
	}

	// The reply is over the message limit, so the session is lost and nothing is guessed from half of the evidence.
	[Fact]
	public async Task ALibraryThatIsTooLong_IsUnknown_AndLogged()
	{
		using ListLoggerProvider log = new();
		await using NetConfLoopbackConnector connector = new([.. _base, LIBRARY_1_1, Module("other-system")]);
		connector.Server.Inject(NetConfServerFault.OversizedReply);
		connector.Server.OversizedReplyBytes = 128 * 1024;
		await using ServiceProvider provider = Provider(connector, log);

		DeviceTypeDetectionResult result = await provider.GetRequiredService<INetConfClient>().DetectDeviceTypeAsync(Target, Token);

		Assert.Null(result.BestMatch);
		Assert.Contains(log.Entries, static entry => entry.Message.Contains("device type is unknown", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ADeviceThatCannotBeReached_IsUnknown_ButARefusedLoginIsThrown(bool refused)
	{
		await using ServiceProvider provider = Provider(new FailingConnector(refused ? new DeviceAuthenticationException("refused") : new DeviceConnectionException("unreachable")));
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		if (refused)
		{
			_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.DetectDeviceTypeAsync(Target, Token));
		}
		else
		{
			Assert.Null((await client.DetectDeviceTypeAsync(Target, Token)).BestMatch);
		}
	}

	[Fact]
	public async Task TheReadOfTheLibrary_IsRecordedLikeAnyOtherRead()
	{
		using NetConfTranscriptFolder folder = new();
		await using NetConfLoopbackConnector connector = new([.. _base, LIBRARY_1_1]);
		connector.Server.Datastores.Load("state", Library("acme-system"));
		await using (ServiceProvider provider = folder.Provider(connector))
		{
			_ = await provider.GetRequiredService<INetConfClient>().DetectDeviceTypeAsync(Target, Token);
		}

		List<TranscriptEntry> entries = await folder.MessagesAsync(Token);

		Assert.Contains(entries, static entry => entry.Direction == TranscriptDirection.Write && entry.Operation == "netconf.detect");
		Assert.Contains(entries, static entry => entry.Direction == TranscriptDirection.Read && entry.Text!.Contains("acme-system", StringComparison.Ordinal));
	}

	private sealed class FailingConnector(Exception failure) : INetConfConnector
	{
		public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default) => throw failure;
	}
}
