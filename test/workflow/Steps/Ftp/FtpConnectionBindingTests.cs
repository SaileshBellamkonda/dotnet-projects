// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>What a connection of type <c>ftp</c> gives the sign-in, and what is refused before any connection to the server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1001", Justification = "The stand-in holds nothing to release; the step disposes its session, which a test asserts.")]
public sealed class FtpConnectionBindingTests
{
	private readonly FakeFtpConnection _server = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AConnection_WithTheDefaults_UsesExplicitTlsOnPort21()
	{
		await SignInAsync(FtpStepsHost.Connection()).ConfigureAwait(true);

		FtpConnectionSettings signIn = Assert.Single(_server.SignIns);
		Assert.Equal(("ftp.example.test", 21, "alice", FtpStepsHost.PASSWORD), (signIn.Host, signIn.Port, signIn.UserName, signIn.Password));
		Assert.Equal(FtpTlsMode.Explicit, signIn.Tls);
		Assert.Null(signIn.CertificateThumbprint);
	}

	[Fact]
	public async Task AConnection_GivesItsPortAndThumbprint()
	{
		await SignInAsync(FtpStepsHost.Connection(("Port", "2121"), ("CertificateThumbprint", new string('A', 64)))).ConfigureAwait(true);

		FtpConnectionSettings signIn = Assert.Single(_server.SignIns);
		Assert.Equal((2121, new string('A', 64)), (signIn.Port, signIn.CertificateThumbprint));
	}

	[Fact]
	public async Task AConnection_WithImplicitTls_UsesPort990()
	{
		await SignInAsync(FtpStepsHost.Connection(("Tls", "Implicit"))).ConfigureAwait(true);

		FtpConnectionSettings signIn = Assert.Single(_server.SignIns);
		Assert.Equal((FtpTlsMode.Implicit, 990), (signIn.Tls, signIn.Port));
	}

	[Fact]
	public async Task AConnection_ReadsItsPasswordFromASecretReference()
	{
		Dictionary<string, string?> settings = FtpStepsHost.Connection(("Auth:Password", "secret:config:Secrets:Ftp"));
		settings["Secrets:Ftp"] = "zq9-referenced";

		await SignInAsync(settings).ConfigureAwait(true);

		Assert.Equal("zq9-referenced", Assert.Single(_server.SignIns).Password);
	}

	[Fact]
	public async Task PlainText_IsUsedOnlyWhereTheOptionsAllowIt()
	{
		Dictionary<string, string?> settings = FtpStepsHost.Connection(("Tls", "None"));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => SignInAsync(settings)).ConfigureAwait(true);
		Assert.Empty(_server.SignIns);

		await SignInAsync(settings, static options => options.AllowPlaintext = true).ConfigureAwait(true);

		Assert.Equal(FtpTlsMode.None, Assert.Single(_server.SignIns).Tls);
	}

	[Theory]
	[InlineData("Type", "imap")]
	[InlineData("Host", null)]
	[InlineData("Auth:UserName", null)]
	[InlineData("Auth:Password", null)]
	[InlineData("Auth:Kind", "OAuth2")]
	[InlineData("Tls", "Auto")]
	[InlineData("Port", "0")]
	[InlineData("Port", "ftp")]
	[InlineData("AllowedSteps:0", "Other/")]
	[InlineData("CertificateThumbprint", "AB:CD")]
	[InlineData("Auth:Password", "secret\r\nDELE /x")]
	[InlineData("Auth:UserName", "alice\nNOOP")]
	public async Task AnUnusableConnection_FailsBeforeConnecting(string key, string? value)
	{
		_ = await Assert.ThrowsAsync<StepFailureException>(() => SignInAsync(FtpStepsHost.Connection((key, value)))).ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	[Fact]
	public async Task AnUnknownConnection_FailsBeforeConnecting()
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1("nobody", "/file", InlineContentBase64: "aGVsbG8="), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(_server.SignIns);
	}

	private async Task SignInAsync(Dictionary<string, string?> settings, Action<FtpStepOptions>? options = null)
	{
		using ServiceProvider provider = FtpStepsHost.Services(_server, options, settings);
		_ = await provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/file", InlineContentBase64: "aGVsbG8="), cancellationToken: Token).ConfigureAwait(true);
	}
}
