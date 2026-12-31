// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>
/// A storage account can repeat what it was sent, in an error it reports or in an answer the client cannot read. Neither the connection string
/// nor the account key in it may then be in the failure, the log or the result of the tester. The fake account repeats both, and the
/// <c>Authorization</c> header of the request.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobStepRedactionTests
{
	private static readonly string _referencedKey = Convert.ToBase64String(Encoding.UTF8.GetBytes("zq9-referenced-account-key"));

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("Put", false, false)]
	[InlineData("Put", false, true)]
	[InlineData("Get", false, false)]
	[InlineData("List", false, true)]
	[InlineData("Delete", false, false)]
	[InlineData("List", true, false)]
	[InlineData("List", true, true)]
	public async Task Step_KeyRepeatedByTheAccount_IsNotInTheFailureOrTheLog(string step, bool unreadableAnswer, bool fromReference)
	{
		string key = fromReference ? _referencedKey : AzureBlobStepsHost.ACCOUNT_KEY;
		string connectionString = string.Empty;
		using FakeBlobServer account = Repeating(key, () => connectionString, unreadableAnswer);
		connectionString = AzureBlobStepsHost.ConnectionString(account.Url, key);
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = AzureBlobStepsHost.Services(
			Settings(account.Url, connectionString, fromReference), static options => options.AllowedDestinations.Add("*"), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(provider, step)).ConfigureAwait(true);

		Assert.Contains(AzureBlobStepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		foreach (string hidden in (string[])[key, connectionString])
		{
			Assert.DoesNotContain(hidden, thrown.ToString(), StringComparison.Ordinal);
			Assert.DoesNotContain(hidden, log.Text, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task TestAsync_KeyRepeatedByTheAccount_IsNotInTheResultOrTheLog()
	{
		string connectionString = string.Empty;
		using FakeBlobServer account = Repeating(_referencedKey, () => connectionString, unreadableAnswer: false);
		connectionString = AzureBlobStepsHost.ConnectionString(account.Url, _referencedKey);
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = AzureBlobStepsHost.Services(Settings(account.Url, connectionString, fromReference: true), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "azure-storage");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>().GetAsync(AzureBlobStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		Assert.DoesNotContain(_referencedKey, result.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(_referencedKey, log.Text, StringComparison.Ordinal);
	}

	private static FakeBlobServer Repeating(string key, Func<string> connectionString, bool unreadableAnswer) => new()
	{
		Answer = authorization =>
		{
			string said = WebUtility.HtmlEncode($"{key} {connectionString()} {authorization}");
			return unreadableAnswer
				? (HttpStatusCode.OK, $"<EnumerationResults><Blobs><Blob><Properties><Content-Length>{said}</Content-Length></Properties></Blob></Blobs></EnumerationResults>")
				: (HttpStatusCode.Forbidden, $"<Error><Code>AuthorizationFailure</Code><Message>{said}</Message></Error>");
		},
	};

	private static Task RunAsync(IServiceProvider provider, string step) => step switch
	{
		"Put" => provider.PutAsync(new AzureBlobPutRequestV1(AzureBlobStepsHost.NAME, "data", "a.txt", Text: "x")),
		"Get" => provider.GetAsync(new AzureBlobGetRequestV1(AzureBlobStepsHost.NAME, "data", "a.txt")),
		"List" => provider.ListAsync(new AzureBlobListRequestV1(AzureBlobStepsHost.NAME, "data")),
		_ => provider.DeleteAsync(new AzureBlobDeleteRequestV1(AzureBlobStepsHost.NAME, "data", "a.txt")),
	};

	private static Dictionary<string, string?> Settings(string address, string connectionString, bool fromReference)
	{
		Dictionary<string, string?> settings = AzureBlobStepsHost.Connection(
			address, ("ConnectionString", fromReference ? "secret:config:Secrets:Storage" : connectionString));
		settings["Secrets:Storage"] = connectionString;
		return settings;
	}
}
