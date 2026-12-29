// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>A <c>Host</c> and a <c>Port</c> written as <c>secret:</c> references, as the connection guide allows for any setting.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailboxSecretSettingTests
{
	private const string HOST_KEY = "mailbox:host";
	private const string PORT_KEY = "mailbox:port";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Searching_ReadsHostAndPortFromTheirSecrets()
	{
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(Settings("127.0.0.1", server.Port.ToString(CultureInfo.InvariantCulture)))
			.BuildServiceProvider();

		MailboxSearchResultV1 result = await provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([4u, 3u], result.Uids);
	}

	[Fact]
	public async Task Searching_WithAPortSecretThatIsNoPort_FailsWithoutQuotingIt()
	{
		using ServiceProvider provider = MailboxHost.Services(Settings("127.0.0.1", "zq9-no-port")).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("'Port'", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9", exception.Message, StringComparison.Ordinal);
	}

	// A server can write its own name in a reply, in letters of either case
	[Fact]
	public async Task AServerErrorThatNamesTheSecretHost_GetsItIntoNoFailureAndNoLog()
	{
		FakeImapServer server = new()
		{
			Handle = static async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await command.WriteAsync($"{command.Tag} NO refused: localhost and LocalHost\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = Build(Settings("localhost", server.Port.ToString(CultureInfo.InvariantCulture)), log);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("refused:", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("localhost", exception.ToString(), StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("localhost", log.Text, StringComparison.OrdinalIgnoreCase);
	}

	// What the system says about a failed connect can name the host or the address it resolved to
	[Theory]
	[InlineData("zq9-mailbox-host.invalid")]
	[InlineData("localhost")]
	public async Task AConnectErrorWithASecretHost_NamesNeitherTheHostNorItsAddress(string host)
	{
		// A port nothing listens on
		System.Net.Sockets.TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		listener.Dispose();
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = Build(
			Settings(host, port.ToString(CultureInfo.InvariantCulture)), log, static options => options.Timeout = TimeSpan.FromSeconds(10));

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);
		IConnectionSource source = provider.GetRequiredService<IConnectionSource>();
		ConnectionDefinition connection = await source.GetForStepAsync("box", "Connections/Test", Token).ConfigureAwait(true);
		ConnectionTestResult tested = await Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "imap")
			.TestAsync(connection, Token)
			.ConfigureAwait(true);

		Assert.All((string[])[host, "127.0.0.1", "::1"], secret =>
		{
			Assert.DoesNotContain(secret, exception.ToString(), StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(secret, log.Text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(secret, tested.ToString(), StringComparison.OrdinalIgnoreCase);
		});
		Assert.False(tested.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.RequestRefused, tested.Reason);
	}

	private static Dictionary<string, string?> Settings(string host, string port)
	{
		Dictionary<string, string?> settings = MailboxHost.Connection("box", 1);
		settings["Connections:box:Host"] = "secret:config:" + HOST_KEY;
		settings["Connections:box:Port"] = "secret:config:" + PORT_KEY;
		settings[HOST_KEY] = host;
		settings[PORT_KEY] = port;
		return settings;
	}

	private static ServiceProvider Build(Dictionary<string, string?> settings, RecordingLoggerFactory log, Action<MailKitMailboxOptions>? options = null)
	{
		ServiceCollection services = MailboxHost.Services(settings, options);
		_ = services.AddSingleton<ILoggerFactory>(log).AddLogging();
		return services.BuildServiceProvider();
	}
}
