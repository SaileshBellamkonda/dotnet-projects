// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.S3;

/// <summary>
/// A store can repeat the keys of a connection, in an error it reports or in an answer the client cannot read. Neither the secret key nor the
/// access key may then be in the failure, the log or the result of the tester. The fake store repeats both, and the <c>Authorization</c> header
/// that was built from them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class S3StepRedactionTests
{
	private const string REFERENCED = "zq9-referenced-secret";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("Put", false, false)]
	[InlineData("Put", false, true)]
	[InlineData("Get", false, false)]
	[InlineData("List", false, true)]
	[InlineData("Delete", false, false)]
	[InlineData("List", true, false)]
	[InlineData("List", true, true)]
	public async Task Step_KeysRepeatedByTheStore_AreNotInTheFailureOrTheLog(string step, bool unreadableAnswer, bool fromReference)
	{
		string secret = fromReference ? REFERENCED : S3StepsHost.SECRET_KEY;
		using FakeS3Server store = Repeating(secret, unreadableAnswer);
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = S3StepsHost.Services(
			Settings(store.Url, fromReference), static options => options.AllowedDestinations.Add("*"), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(provider, step)).ConfigureAwait(true);

		Assert.Contains(S3StepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		foreach (string hidden in (string[])[secret, S3StepsHost.ACCESS_KEY])
		{
			Assert.DoesNotContain(hidden, thrown.ToString(), StringComparison.Ordinal);
			Assert.DoesNotContain(hidden, log.Text, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task TestAsync_KeysRepeatedByTheStore_AreNotInTheResultOrTheLog()
	{
		using FakeS3Server store = Repeating(REFERENCED, unreadableAnswer: false);
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = S3StepsHost.Services(Settings(store.Url, fromReference: true), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "s3");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>().GetAsync(S3StepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		Assert.DoesNotContain(REFERENCED, result.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(REFERENCED, log.Text, StringComparison.Ordinal);
	}

	private static FakeS3Server Repeating(string secret, bool unreadableAnswer) => new()
	{
		Answer = authorization =>
		{
			string said = WebUtility.HtmlEncode($"{secret} {S3StepsHost.ACCESS_KEY} {authorization}");
			return unreadableAnswer
				? (HttpStatusCode.OK, $"<ListBucketResult><KeyCount>{said}</KeyCount></ListBucketResult>")
				: (HttpStatusCode.Forbidden, $"<Error><Code>AccessDenied</Code><Message>{said}</Message></Error>");
		},
	};

	private static Task RunAsync(IServiceProvider provider, string step) => step switch
	{
		"Put" => provider.PutAsync(new S3PutRequestV1(S3StepsHost.NAME, "data", "a.txt", Text: "x")),
		"Get" => provider.GetAsync(new S3GetRequestV1(S3StepsHost.NAME, "data", "a.txt")),
		"List" => provider.ListAsync(new S3ListRequestV1(S3StepsHost.NAME, "data")),
		_ => provider.DeleteAsync(new S3DeleteRequestV1(S3StepsHost.NAME, "data", "a.txt")),
	};

	private static Dictionary<string, string?> Settings(string url, bool fromReference)
	{
		if (!fromReference)
		{
			return S3StepsHost.Connection(url);
		}

		Dictionary<string, string?> settings = S3StepsHost.Connection(url, ("Auth:SecretAccessKey", "secret:config:Secrets:S3"));
		settings["Secrets:S3"] = REFERENCED;
		return settings;
	}
}
