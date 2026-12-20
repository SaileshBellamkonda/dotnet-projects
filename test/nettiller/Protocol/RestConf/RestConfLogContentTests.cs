// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of when the RESTCONF package logs and what a line holds. The expectations come from the design of the log block: the steps of a connection and the failures that reach the caller are Debug (the caller owns reporting them),
/// a redirect that is not followed and a response over the limit are Warnings, and no line quotes a path, a query, a header, a body or a credential. Each case runs the real client over the loopback server of the project.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfLogContentTests
{
	private const string HOST = "device.invalid";

	private const string PATH_CANARY = "canary-key-value";

	private const string QUERY_CANARY = "canary-field-name";

	private const string BODY_CANARY = "canary-leaf-value";

	private const string MESSAGE_CANARY = "canary-device-message";

	private const string LOCATION_CANARY = "canary-redirect-target";

	private static readonly string[] _canaries = [PATH_CANARY, QUERY_CANARY, BODY_CANARY, MESSAGE_CANARY, LOCATION_CANARY, "restconf-canary-password"];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static RecordedLogEntry[] PackageEntries(RestConfContractHarness harness) => [.. harness.Sinks.LogEntries.Where(static entry => entry.EventId is >= RestConfLog.FIRST and <= RestConfLog.LAST)];

	private static Task<RestConfResponse> GetAsync(RestConfContractHarness harness, DeviceTarget? target = null) =>
		harness.Client.GetAsync(target ?? harness.Target(HOST), new() { Path = $"ietf-interfaces:interfaces/interface={PATH_CANARY}", Query = new() { Fields = QUERY_CANARY } }, Token);

	private static Task<RestConfResponse> PutAsync(RestConfContractHarness harness) =>
		harness.Client.PutAsync(
			harness.Target(HOST),
			new() { Path = "ietf-interfaces:interfaces", Body = new() { Encoding = RestConfEncoding.Json, Content = $$$"""{"ietf-interfaces:interfaces":{"password":"{{{BODY_CANARY}}}"}}""" } },
			Token);

	// A device that holds the resource that GetAsync asks for, so that a fault damages an answer that carries a body.
	private static RestConfContractHarness Harness(Action<RestConfOptions>? configure = null)
	{
		RestConfContractHarness harness = new(configure);
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed($$$"""{"ietf-interfaces:interfaces":{"interface":[{"name":"{{{PATH_CANARY}}}"}]}}""");
		return harness;
	}

	/// <summary>
	/// Verifies that opening a connection logs its start and its end at Debug, with the endpoint and nothing else, and in that order.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task OpeningAConnection_LogsTheStartAndTheEnd_AtDebug()
	{
		await using RestConfContractHarness harness = Harness();

		await using (await harness.Client.OpenAsync(harness.Target(HOST), Token))
		{
		}

		// The loopback device holds no YANG library, so the read of its description is answered with 404, which is logged as a refused request; the steps of the connection are the other two.
		RecordedLogEntry[] entries = [.. PackageEntries(harness).Where(static entry => entry.EventId != 7207)];
		Assert.Equal([7203, 7204], entries.Select(static entry => entry.EventId));
		Assert.All(entries, entry =>
		{
			Assert.Equal(LogLevel.Debug, entry.Level);
			Assert.Contains($"{HOST}:443", entry.Text, StringComparison.Ordinal);
		});
		Assert.Contains("Basic", entries[0].Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connect that fails is logged at Debug with the name of the failure type, and that the failure still reaches the caller.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task AFailedConnect_IsLoggedWithTheTypeOfTheFailure()
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget unreachable = harness.Target(HOST) with { Host = "not a host" };

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => harness.Client.GetAsync(unreachable, new() { Path = "ietf-interfaces:interfaces" }, Token));

		RecordedLogEntry failed = Assert.Single(PackageEntries(harness), static entry => entry.EventId == 7205);
		Assert.Equal(LogLevel.Debug, failed.Level);
		Assert.Contains(nameof(DeviceConnectionException), failed.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a request the device refuses is logged at Debug with its method and status, and that a request it carries out is not logged at all.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task ARefusedRequest_IsLoggedWithMethodAndStatus_AndASuccessIsNot()
	{
		await using RestConfContractHarness harness = Harness();
		_ = await PutAsync(harness);
		Assert.DoesNotContain(PackageEntries(harness), static entry => entry.EventId >= 7206);

		harness.Server.Faults.Add(RestConfFault.Status(409, "in-use"));
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => PutAsync(harness));

		RecordedLogEntry refused = Assert.Single(PackageEntries(harness), static entry => entry.EventId == 7207);
		Assert.Equal(LogLevel.Debug, refused.Level);
		Assert.Contains("PUT", refused.Text, StringComparison.Ordinal);
		Assert.Contains("409", refused.Text, StringComparison.Ordinal);
		Assert.Contains(HOST, refused.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a redirect is logged as a Warning, with its status and not its target, because the client does not follow it and the cause is often a wrong root path.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task ARedirect_IsLoggedAsAWarning_WithoutItsTarget()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Redirect($"https://{LOCATION_CANARY}.invalid/restconf/data"));

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness));

		RecordedLogEntry redirect = Assert.Single(PackageEntries(harness), static entry => entry.EventId == 7208);
		Assert.Equal(LogLevel.Warning, redirect.Level);
		Assert.Contains("302", redirect.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(PackageEntries(harness), static entry => entry.EventId == 7207);
	}

	/// <summary>
	/// Verifies that an answer over <see cref="RestConfOptions.MaxResponseBytes"/> is logged as a Warning, for a read, which fails, and for a write that the device carried out, whose answer is lost.
	/// </summary>
	/// <param name="write">Whether the request changes the device.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AResponseOverTheLimit_IsLoggedAsAWarning(bool write)
	{
		await using RestConfContractHarness harness = Harness(static options => options.MaxResponseBytes = 1024);
		harness.Server.Faults.Add(RestConfFault.BodyOfLength(4096));

		if (write)
		{
			_ = await PutAsync(harness);
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => GetAsync(harness));
		}

		RecordedLogEntry exceeded = Assert.Single(PackageEntries(harness), static entry => entry.EventId == 7209);
		Assert.Equal(LogLevel.Warning, exceeded.Level);
		Assert.Contains(HOST, exceeded.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a request that fails on the connection is logged at Debug with the name of the failure type.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task ABrokenRequest_IsLoggedWithTheTypeOfTheFailure()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ConnectionFailure);

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => GetAsync(harness));

		RecordedLogEntry failed = Assert.Single(PackageEntries(harness), static entry => entry.EventId == 7206);
		Assert.Equal(LogLevel.Debug, failed.Level);
		Assert.Contains(nameof(DeviceConnectionException), failed.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that no line of the whole run holds what a request or an answer carries: the key value in the path, the query, the body, the text of an error of the device, the target of a redirect and the credentials. Every kind of failure that
	/// the package logs runs once, so that each message of the block is written at least once, and the test names how many were.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task NoLine_HoldsAPathAQueryABodyAHeaderOrASecret()
	{
		await using RestConfContractHarness harness = Harness(static options => options.MaxResponseBytes = 1024);
		string error = $$$"""{"ietf-restconf:errors":{"error":[{"error-type":"application","error-tag":"invalid-value","error-path":"/ex:a[k='{{{PATH_CANARY}}}']","error-message":"{{{MESSAGE_CANARY}}}"}]}}""";
		DeviceTarget unreachable = harness.Target(HOST) with { Host = "not a host" };

		await using (await harness.Client.OpenAsync(harness.Target(HOST), Token))
		{
		}

		foreach (RestConfFault fault in (RestConfFault[])[RestConfFault.ErrorBody(400, error), RestConfFault.ErrorBody(401, error), RestConfFault.Redirect($"https://{LOCATION_CANARY}.invalid/"), RestConfFault.BodyOfLength(4096), RestConfFault.ConnectionFailure])
		{
			harness.Server.Faults.Add(fault);
			_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness));
		}

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => GetAsync(harness, unreachable));

		int[] written = [.. PackageEntries(harness).Select(static entry => entry.EventId).Distinct().Order()];
		Assert.Equal([7203, 7204, 7205, 7206, 7207, 7208, 7209], written);
		foreach (string canary in _canaries)
		{
			Assert.DoesNotContain(harness.Sinks.LogEntries, entry => entry.Text.Contains(canary, StringComparison.Ordinal));
		}
	}
}
