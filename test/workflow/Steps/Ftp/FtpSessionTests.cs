// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// The steps with the real client against <see cref="FakeFtpsServer"/>: which certificate is accepted on the control and on a data
/// connection, that nothing is sent without TLS unless a connection and the options both say so, where the data connection goes and what
/// a server can make the step read or accept.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class FtpSessionTests
{
	private const string CONTENT = "a,b,c";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The version is what is asserted.")]
	public async Task APinnedServer_TakesAndGivesContentOverTlsOnly(bool implicitTls, bool withoutMlst)
	{
		await using FakeFtpsServer server = new() { ImplicitTls = implicitTls, KnowsMlst = !withoutMlst };
		using ServiceProvider provider = Services(server, Pinned(server, ("Tls", implicitTls ? "Implicit" : "Explicit")));

		_ = await UploadAsync(provider).ConfigureAwait(true);
		FtpTransferResultV1 result = await DownloadAsync(provider).ConfigureAwait(true);

		Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes(CONTENT)), result.ContentBase64);
		Assert.Equal(CONTENT.Length, server.BytesReceived);
		Assert.All(server.Commands.Where(static entry => !entry.Command.StartsWith("AUTH", StringComparison.Ordinal)), static entry => Assert.True(entry.Encrypted));
		Assert.Contains("PROT P", server.Commands.Select(static entry => entry.Command));

		// With TLS 1.3 an upload can leave a cut file on the server without any error
		Assert.Equal(SslProtocols.Tls12, server.DataProtocol);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
	public async Task ACertificateThatIsNeitherTrustedNorPinned_GetsNoSignIn(string? thumbprint)
	{
		await using FakeFtpsServer server = new();
		using ServiceProvider provider = Services(server, Settings(server, ("CertificateThumbprint", thumbprint)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains("certificate", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "USER" or "PASS");
	}

	// The control connection is fine; who answers the data connection is someone else
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ADataConnectionWithAnotherCertificate_CarriesNothing(bool upload)
	{
		await using FakeFtpsServer server = new() { DataCertificate = FakeFtpsServer.SelfSigned() };
		server.Files["/file"] = Encoding.UTF8.GetBytes(CONTENT);
		using ServiceProvider provider = Services(server, Pinned(server));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => upload ? UploadAsync(provider) : DownloadAsync(provider))
			.ConfigureAwait(true);

		AssertDataCertificateRefused(failure);
		Assert.Equal(0, server.BytesReceived);
	}

	// A pin names the only certificate: one that the system would trust is refused like any other
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ATrustedCertificateThatIsNotThePinnedOne_GetsNoSignIn(bool implicitTls)
	{
		await using FakeFtpsServer server = new() { ImplicitTls = implicitTls };
		using X509Certificate2 pinned = FakeFtpsServer.SelfSigned();
		using ServiceProvider provider = Trusting(Settings(
			server, ("Tls", implicitTls ? "Implicit" : "Explicit"), ("CertificateThumbprint", pinned.GetCertHashString(HashAlgorithmName.SHA256))));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains("certificate", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "USER" or "PASS");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ADataConnectionWithATrustedCertificateThatIsNotThePinnedOne_CarriesNothing(bool upload)
	{
		await using FakeFtpsServer server = new() { DataCertificate = FakeFtpsServer.SelfSigned() };
		server.Files["/file"] = Encoding.UTF8.GetBytes(CONTENT);
		using ServiceProvider provider = Trusting(Pinned(server));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => upload ? UploadAsync(provider) : DownloadAsync(provider))
			.ConfigureAwait(true);

		AssertDataCertificateRefused(failure);
		Assert.Equal(0, server.BytesReceived);
	}

	// On Windows a refused data connection can surface as the server not answering in time; nothing is carried either way
	private static void AssertDataCertificateRefused(StepFailureException failure)
		=> Assert.True(
			failure.Message.Contains("certificate", StringComparison.Ordinal)
				|| (OperatingSystem.IsWindows() && failure.Message.Contains("The server did not answer in time.", StringComparison.Ordinal)),
			failure.Message);

	// Without a pin, and with the certificate that is pinned, what the system trusts is taken as before
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ATrustedCertificate_IsTakenWithoutAPinAndByItsOwnPin(bool pinned)
	{
		await using FakeFtpsServer server = new();
		using ServiceProvider provider = Trusting(pinned ? Pinned(server) : Settings(server));

		FtpTransferResultV1 result = await UploadAsync(provider).ConfigureAwait(true);

		Assert.Equal(CONTENT.Length, result.ByteCount);
	}

	[Fact]
	public async Task TestingAConnection_WithATrustedCertificateThatIsNotThePinnedOne_IsRefused()
	{
		await using FakeFtpsServer server = new();
		using X509Certificate2 pinned = FakeFtpsServer.SelfSigned();
		using ServiceProvider provider = Trusting(Settings(server, ("CertificateThumbprint", pinned.GetCertHashString(HashAlgorithmName.SHA256))));
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "ftp");
		ConnectionDefinition connection = (await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(FtpStepsHost.NAME, Token).ConfigureAwait(true))!;

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "USER" or "PASS");
	}

	[Fact]
	public async Task AServerWithoutTls_GetsNoSignIn()
	{
		await using FakeFtpsServer server = new() { RefusesTls = true };
		using ServiceProvider provider = Services(server, Pinned(server), static options => options.AllowPlaintext = true);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains("TLS", failure.Message, StringComparison.Ordinal);
		Assert.Contains("AUTH", server.Verbs);
		Assert.DoesNotContain(server.Verbs, static verb => verb is "USER" or "PASS");
	}

	[Fact]
	public async Task AServerThatRefusesToProtectData_GetsNoContent()
	{
		await using FakeFtpsServer server = new() { RefusesProtection = true };
		using ServiceProvider provider = Services(server, Pinned(server));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.DoesNotContain(server.Verbs, static verb => verb is "STOR" or "PASV");
	}

	// 203.0.113.0/24 is an address for documentation, which the library takes for a public one and would connect to
	[Fact]
	public async Task TheAddressInAPassiveReply_IsIgnored()
	{
		await using FakeFtpsServer server = new() { PassiveAddress = "203,0,113,5" };
		using ServiceProvider provider = Services(server, Settings(server, ("Tls", "None")), static options => options.AllowPlaintext = true);

		_ = await UploadAsync(provider).ConfigureAwait(true);

		Assert.Equal(CONTENT, Encoding.UTF8.GetString(server.Files["/file"]));
		Assert.All(server.Commands, static entry => Assert.False(entry.Encrypted));
	}

	[Fact]
	public async Task AReplyLineWithoutEnd_IsNotReadToItsEnd()
	{
		await using FakeFtpsServer server = new() { EndlessGreeting = true };
		using ServiceProvider provider = Services(server, Pinned(server));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains("more than the step reads", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(2, "226 Transfer complete")]
	[InlineData(null, "426 Connection closed; transfer aborted")]
	public async Task ADownloadThatIsNotComplete_LeavesNoFile(int? sent, string reply)
	{
		using TemporaryFolder folder = new();
		await using FakeFtpsServer server = new() { BytesSent = sent, TransferReply = reply };
		server.Files["/file"] = Encoding.UTF8.GetBytes(CONTENT);
		using ServiceProvider provider = Services(server, Pinned(server), options => options.AllowedRoots.Add(folder.Root));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().DownloadV1Async(
			new FtpDownloadRequestV1(FtpStepsHost.NAME, "/file", folder.PathOf("file")), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Root));
	}

	[Fact]
	public async Task AnUploadThatTheServerDoesNotConfirm_Fails()
	{
		await using FakeFtpsServer server = new() { TransferReply = "552 Out of space" };
		using ServiceProvider provider = Services(server, Pinned(server));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains("552", failure.Message, StringComparison.Ordinal);
	}

	// A server can confirm a transfer of which it kept a part only
	[Theory]
	[InlineData("213 2")]
	[InlineData("213 9")]
	public async Task AnUploadThatTheServerHoldsInAnotherSize_Fails(string sizeReply)
	{
		await using FakeFtpsServer server = new() { SizeReply = sizeReply };
		using ServiceProvider provider = Services(server, Pinned(server));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => UploadAsync(provider)).ConfigureAwait(true);

		Assert.Contains($"holds {sizeReply[4..]} bytes", failure.Message, StringComparison.Ordinal);

		// The size of the binary form is asked for, which is the one that was sent
		Assert.Equal(
			"TYPE I",
			server.Commands.Select(static entry => entry.Command)
				.TakeWhile(static command => !command.StartsWith("SIZE", StringComparison.Ordinal))
				.Last(static command => command.StartsWith("TYPE", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData(true, "550 SIZE is not allowed here")]
	[InlineData(true, "502 not implemented")]
	[InlineData(false, null)]
	public async Task AnUploadWhoseSizeTheServerDoesNotSay_Succeeds(bool knowsSize, string? sizeReply)
	{
		await using FakeFtpsServer server = new() { KnowsSize = knowsSize, SizeReply = sizeReply };
		using ServiceProvider provider = Services(server, Pinned(server));

		FtpTransferResultV1 result = await UploadAsync(provider).ConfigureAwait(true);

		Assert.Equal(CONTENT.Length, result.ByteCount);
		Assert.Equal(knowsSize, server.Verbs.Contains("SIZE"));
	}

	[Fact]
	public async Task NothingThatIsLogged_HoldsThePassword()
	{
		await using FakeFtpsServer server = new();
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = FtpStepsHost.Services(server: null, settings: Pinned(server), log: log);

		_ = await UploadAsync(provider).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", log.Text, StringComparison.Ordinal);
	}

	// There is one tester for every service key, so the unkeyed options say what it may do
	[Theory]
	[InlineData(false, ConnectionFailureReason.RequestRefused)]
	[InlineData(true, ConnectionFailureReason.None)]
	public async Task TestingAPlainConnection_FollowsTheUnkeyedOptions(bool allowed, ConnectionFailureReason expected)
	{
		await using FakeFtpsServer server = new();
		using ServiceProvider provider = Services(server, Settings(server, ("Tls", "None")), options => options.AllowPlaintext = allowed);
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "ftp");
		ConnectionDefinition connection = (await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(FtpStepsHost.NAME, Token).ConfigureAwait(true))!;

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal(expected, result.Reason);
	}

	private static Dictionary<string, string?> Settings(FakeFtpsServer server, params (string Key, string? Value)[] changes)
		=> FtpStepsHost.Connection([("Host", "127.0.0.1"), ("Port", server.Port.ToString(CultureInfo.InvariantCulture)), .. changes]);

	private static Dictionary<string, string?> Pinned(FakeFtpsServer server, params (string Key, string? Value)[] changes)
		=> Settings(server, [("CertificateThumbprint", server.Thumbprint), .. changes]);

	private static ServiceProvider Services(FakeFtpsServer server, Dictionary<string, string?> settings, Action<FtpStepOptions>? options = null)
	{
		Assert.NotEqual(0, server.Port);
		return FtpStepsHost.Services(server: null, options, settings);
	}

	// The steps on a worker whose operating system trusts whatever it is shown
	private static ServiceProvider Trusting(Dictionary<string, string?> settings)
		=> FtpStepsHost.Services(server: null, settings: settings, rules: new FtpSessionRules { SystemVerdict = static _ => SslPolicyErrors.None });

	private static Task<FtpTransferResultV1> UploadAsync(IServiceProvider provider) => provider.Steps().UploadV1Async(
		new FtpUploadRequestV1(FtpStepsHost.NAME, "/file", InlineContentBase64: Convert.ToBase64String(Encoding.UTF8.GetBytes(CONTENT))),
		cancellationToken: Token);

	private static Task<FtpTransferResultV1> DownloadAsync(IServiceProvider provider) => provider.Steps().DownloadV1Async(
		new FtpDownloadRequestV1(FtpStepsHost.NAME, "/file", ReturnInlineContent: true), cancellationToken: Token);
}
