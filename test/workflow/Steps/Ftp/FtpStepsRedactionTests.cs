// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using FluentFTP.Exceptions;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// An FTP server can repeat the password of a sign-in in a reply. What it says reaches the failure and the log without it: as it is, without
/// the spaces around it, and when it comes from a secret reference. The tester result holds no text of the server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000", Justification = "The stand-in holds nothing to release; the step disposes its session, which a test asserts.")]
public sealed class FtpStepsRedactionTests
{
	// Stays in the text, to show that the reply was quoted and not dropped
	private const string SAID = "said-by-server";

	private const string MARK = "zq9";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public static TheoryData<string, string, bool, bool> Repeats()
	{
		TheoryData<string, string, bool, bool> data = [];
		foreach (bool atSignIn in (bool[])[true, false])
		{
			foreach (bool reply in (bool[])[true, false])
			{
				data.Add(FtpStepsHost.PASSWORD, FtpStepsHost.PASSWORD, atSignIn, reply);
				data.Add($"  {MARK} padded secret  ", $"{MARK} padded secret", atSignIn, reply);
			}
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Repeats))]
	public async Task WhatTheServerRepeats_IsNotInTheFailureOrTheLog(string password, string repeated, bool atSignIn, bool reply)
	{
		await AssertRedactedAsync(FtpStepsHost.Connection(("Auth:Password", password)), repeated, atSignIn, reply).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ASecretFromAReference_IsNotInTheFailureOrTheLog(bool atSignIn)
	{
		Dictionary<string, string?> settings = FtpStepsHost.Connection(("Auth:Password", "secret:config:Secrets:Ftp"));
		settings["Secrets:Ftp"] = $"{MARK}-referenced-secret";

		await AssertRedactedAsync(settings, $"{MARK}-referenced-secret", atSignIn, reply: true).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TestingAConnection_KeepsNoTextOfTheServer(bool refused)
	{
		FakeFtpConnection server = new()
		{
			SignInFailure = refused
				? new FtpAuthenticationException("530", $"{SAID} {FtpStepsHost.PASSWORD}")
				: new IOException($"{SAID} {FtpStepsHost.PASSWORD}"),
		};
		using ServiceProvider provider = FtpStepsHost.Services(server);
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "ftp");
		ConnectionDefinition connection = (await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(FtpStepsHost.NAME, Token).ConfigureAwait(true))!;

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal(refused ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Unreachable, result.Reason);
		Assert.DoesNotContain(MARK, result.ToString(), StringComparison.Ordinal);
	}

	private static async Task AssertRedactedAsync(Dictionary<string, string?> settings, string repeated, bool atSignIn, bool reply)
	{
		Exception error = reply ? new FtpCommandException("530", $"{SAID} {repeated}") : new IOException($"{SAID} {repeated}");
		FakeFtpConnection server = atSignIn ? new() { SignInFailure = error } : new() { Failure = error };
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = FtpStepsHost.Services(server, settings: settings, log: log);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/file", InlineContentBase64: "aGVsbG8="), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains(SAID, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARK, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(SAID, log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(MARK, log.Text, StringComparison.Ordinal);
	}
}
