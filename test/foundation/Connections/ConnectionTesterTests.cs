// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests the tester of <c>http</c> connections against servers on the loopback address. Every call has a time limit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionTesterTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectionTesterTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	[Theory]
	[InlineData(null, "GET /api/ HTTP/1.1")]
	[InlineData("health?full=1", "GET /api/health?full=1 HTTP/1.1")]
	public async Task ASuccessfulAnswer_PassesAfterOneGetOfTheTestPath(string? path, string line)
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("204 No Content"));
		using ConnectionHost host = Host(server, ("TestPath", path));

		ConnectionTestResult result = await TestAsync(host);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal(ConnectionFailureReason.None, result.Reason);
		Assert.True(result.Latency > TimeSpan.Zero);
		Assert.StartsWith(line, Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	// One request each: a test says what the service answers now, not what it would after more tries.
	[Theory]
	[InlineData("401 Unauthorized", 4, ConnectionFailureReason.Unauthorized)]
	[InlineData("403 Forbidden", 4, ConnectionFailureReason.Unauthorized)]
	[InlineData("404 Not Found", 4, ConnectionFailureReason.Rejected)]
	[InlineData("429 Too Many Requests", 4, ConnectionFailureReason.Rejected)]
	[InlineData("302 Found", 3, ConnectionFailureReason.Rejected)]
	[InlineData("503 Service Unavailable", 5, ConnectionFailureReason.Rejected)]
	public async Task AnAnswerWithoutSuccess_FailsAfterOneRequest(string status, int statusClass, ConnectionFailureReason reason)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status, "zq9body"));
		using ConnectionHost host = Host(server);

		ConnectionTestResult result = await TestAsync(host);

		Assert.False(result.Succeeded);
		Assert.Equal(statusClass, result.StatusClass);
		Assert.Equal(reason, result.Reason);
		_ = Assert.Single(server.Requests);
		Assert.DoesNotContain("zq9", result.ToString(), StringComparison.Ordinal);
	}

	// The body is not read, so neither one that ends early nor one above the limit of the connection fails the test.
	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nContent-Length: 500\r\nConnection: close\r\n\r\nshort")]
	[InlineData("HTTP/1.1 200 OK\r\nContent-Length: 30\r\nConnection: close\r\n\r\n012345678901234567890123456789")]
	public async Task TheBody_IsNotRead(string answer)
	{
		using TokenServer server = new((_, _) => answer);
		using ConnectionHost host = Host(server, ("MaxResponseBytes", "20"));

		ConnectionTestResult result = await TestAsync(host);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
	}

	[Theory]
	[InlineData("Network:AllowLoopback", "false", ConnectionFailureReason.AddressBlocked)]
	[InlineData("Limits:AllowedMethods:0", "POST", ConnectionFailureReason.RequestRefused)]
	[InlineData("TestPath", "../other", ConnectionFailureReason.RequestRefused)]
	[InlineData("BaseAddress", "secret:env:GOLDBULL_NOT_SET", ConnectionFailureReason.SecretUnavailable)]
	[InlineData("BaseAddress", "not an address", ConnectionFailureReason.RequestRefused)]
	public async Task AConnectionThatCannotBeUsed_FailsWithTheReason(string key, string value, ConnectionFailureReason reason)
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(server, (key, value));

		ConnectionTestResult result = await TestAsync(host);

		Assert.False(result.Succeeded);
		Assert.Null(result.StatusClass);
		Assert.Equal(reason, result.Reason);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task AServiceThatIsNotThere_FailsAsUnreachable()
	{
		// The port of a listener that has stopped refuses the connection
		using TcpListener listener = new(IPAddress.Loopback, port: 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		using TokenServer server = new();
		using ConnectionHost host = Host(server, ("BaseAddress", string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/")));

		ConnectionTestResult result = await TestAsync(host);

		Assert.Null(result.StatusClass);
		Assert.Equal(ConnectionFailureReason.Unreachable, result.Reason);
	}

	[Fact]
	public async Task ASilentService_FailsWithTimeout()
	{
		using TokenServer server = new() { Hold = new TaskCompletionSource().Task };
		using ConnectionHost host = Host(server, ("Timeout", "00:00:00.2"));

		ConnectionTestResult result = await TestAsync(host);

		Assert.Equal(ConnectionFailureReason.Timeout, result.Reason);
	}

	// Who may use the connection is for the caller to check, which knows the step; the tester takes the definition it is given.
	[Fact]
	public async Task AConnectionLimitedToSomeSteps_CanBeTested()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host);

		Assert.True(result.Succeeded);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass disposable objects into unawaited tasks", Justification = "The task is awaited before the host goes.")]
	public async Task ACancelledTest_IsCancelled()
	{
		using TokenServer server = new() { Hold = new TaskCompletionSource().Task };
		using ConnectionHost host = Host(server);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(_limit.Token);
		Task<ConnectionTestResult> test = TestAsync(host, caller.Token);
		await server.Arrived.WaitAsync(_limit.Token).ConfigureAwait(true);

		await caller.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test);
	}

	private static ConnectionHost Host(TokenServer server, params (string Key, string? Value)[] more)
	{
		Dictionary<string, string?> settings = new(StringComparer.OrdinalIgnoreCase)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address.GetLeftPart(UriPartial.Authority) + "/api/",
			["Connections:crm:Network:AllowLoopback"] = "true",
		};
		foreach ((string key, string? value) in more)
		{
			settings["Connections:crm:" + key] = value;
		}

		return new ConnectionHost(settings);
	}

	private async Task<ConnectionTestResult> TestAsync(ConnectionHost host, CancellationToken? cancellationToken = null)
	{
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>());
		Assert.Equal("http", tester.Type);
		ConnectionDefinition connection = await host.GetAsync("crm").ConfigureAwait(true);
		return await tester.TestAsync(connection, cancellationToken ?? _limit.Token).ConfigureAwait(true);
	}
}
