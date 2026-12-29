// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

using FluentFTP.Exceptions;

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Ftp.Internal;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// An FTP server can repeat the password of a sign-in in a reply. What it says reaches the failure and the log without it: as it is, without
/// the spaces around it, and when it comes from a secret reference. So does a host that comes from one. The tester result holds no text of
/// the server.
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

	[Fact]
	public async Task AHostFromASecretReference_IsNotInTheFailure()
	{
		Dictionary<string, string?> settings = FtpStepsHost.Connection(("Host", "secret:config:Secrets:Host"));
		settings["Secrets:Host"] = $"{MARK}.internal.test";
		FakeFtpConnection server = new() { Failure = new IOException($"{SAID} {MARK.ToUpperInvariant()}.INTERNAL.TEST:21") };

		StepFailureException failure = await UploadFailureAsync(server, settings).ConfigureAwait(true);

		Assert.Contains(SAID, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARK, failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task WhenTheSecretsCannotBeReadForRedaction_TheReplyIsLeftOut()
	{
		FakeFtpConnection server = new() { Failure = new FtpCommandException("550", SAID) };

		StepFailureException failure = await UploadFailureAsync(
			server, replace: static services => services.Replace(ServiceDescriptor.Singleton<IConnectionRedactor>(new UnreadableRedactor())))
			.ConfigureAwait(true);

		Assert.DoesNotContain(SAID, failure.Message, StringComparison.Ordinal);
		Assert.Contains("cannot be read", failure.Message, StringComparison.Ordinal);
	}

	// A failure of these kinds can quote what the server sent, or name the address a secret resolved to
	[Fact]
	public async Task AFailureOfTheNetworkOrOfAnUnforeseenKind_SaysItsKindOnly()
	{
		SocketException socket = new((int)SocketError.ConnectionRefused, $"{SAID} {MARK}.internal.test");

		StepFailureException unreachable = await UploadFailureAsync(new FakeFtpConnection { SignInFailure = socket }).ConfigureAwait(true);
		StepFailureException unforeseen = await UploadFailureAsync(new FakeFtpConnection { Failure = new FormatException(SAID) }).ConfigureAwait(true);

		Assert.Equal("The server could not be reached: ConnectionRefused.", unreachable.Message);
		Assert.Equal("The Ftp step failed with FormatException.", unforeseen.Message);
	}

	[Fact]
	public async Task AConnectionStoreThatFails_FailsTheStepBeforeConnecting()
	{
		FakeFtpConnection server = new();

		StepFailureException failure = await UploadFailureAsync(
			server, replace: static services => services.Replace(ServiceDescriptor.Singleton<IConnectionSource>(new UnreadableSource())))
			.ConfigureAwait(true);

		Assert.Equal("The store is offline.", failure.Message);
		Assert.Empty(server.SignIns);
	}

	[Theory]
	[InlineData("own-timeout", ConnectionFailureReason.Timeout)]
	[InlineData("timeout", ConnectionFailureReason.Timeout)]
	[InlineData("socket", ConnectionFailureReason.Unreachable)]
	[InlineData("reply-limit", ConnectionFailureReason.ResponseTooLarge)]
	[InlineData("connection", ConnectionFailureReason.SecretUnavailable)]
	[InlineData("reply", ConnectionFailureReason.Rejected)]
	public async Task TestingAConnection_SaysWhyTheSignInFailed(string failure, ConnectionFailureReason expected)
	{
		FakeFtpConnection server = new()
		{
			SignInFailure = failure switch
			{
				"own-timeout" => new OperationCanceledException(),
				"timeout" => new TimeoutException(),
				"socket" => new SocketException((int)SocketError.HostNotFound),
				"reply-limit" => new FtpReplyLimitException(),
				"connection" => new ConnectionException(FtpStepsHost.NAME, ConnectionFailureReason.SecretUnavailable),
				_ => new FtpCommandException("421", "Too many users."),
			},
		};

		ConnectionTestResult result = await TestConnectionAsync(server, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(expected, result.Reason);
	}

	// A caller that gives up gets its cancellation, not a result that blames the server
	[Fact]
	public async Task TestingAConnection_WhenTheCallerCancels_IsCancelled()
	{
		using CancellationTokenSource caller = new();
		await caller.CancelAsync().ConfigureAwait(true);
		FakeFtpConnection server = new() { SignInFailure = new OperationCanceledException(caller.Token) };

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TestConnectionAsync(server, caller.Token)).ConfigureAwait(true);
	}

	private static async Task<ConnectionTestResult> TestConnectionAsync(FakeFtpConnection server, CancellationToken cancellationToken)
	{
		using ServiceProvider provider = FtpStepsHost.Services(server);
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "ftp");
		ConnectionDefinition connection = (await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(FtpStepsHost.NAME, Token).ConfigureAwait(true))!;
		return await tester.TestAsync(connection, cancellationToken).ConfigureAwait(true);
	}

	private static async Task<StepFailureException> UploadFailureAsync(
		FakeFtpConnection server, Dictionary<string, string?>? settings = null, Action<IServiceCollection>? replace = null)
	{
		using ServiceProvider provider = FtpStepsHost.Services(server, settings: settings, replace: replace);
		return await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().UploadV1Async(
			new FtpUploadRequestV1(FtpStepsHost.NAME, "/file", InlineContentBase64: "aGVsbG8="), cancellationToken: Token)).ConfigureAwait(true);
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

	private sealed class UnreadableRedactor : IConnectionRedactor
	{
		public ValueTask<IConnectionRedaction> CreateAsync(
			ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("The secret store is offline.");
	}

	private sealed class UnreadableSource : IConnectionSource
	{
		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("The store is offline.");
	}
}
