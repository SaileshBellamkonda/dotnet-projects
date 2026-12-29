// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Mail.Internal;

using MailKit.Security;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Builds the mailbox steps over connections of the configuration, as a host does.</summary>
/// <remarks>
/// The servers of the tests have no certificate that a client trusts, and the steps take none that they do not trust. So unless a test says
/// otherwise, the connect function is replaced by one without TLS.
/// </remarks>
internal static class MailboxHost
{
	public const string PASSWORD = "zq9 \"mailbox\" secret";

	/// <summary>Gets the settings of a connection named <paramref name="name"/> that signs in to a server on the loopback interface.</summary>
	public static Dictionary<string, string?> Connection(string name, int port, string userName = "alice", string password = PASSWORD) => new()
	{
		[$"Connections:{name}:Type"] = "imap",
		[$"Connections:{name}:Host"] = "127.0.0.1",
		[$"Connections:{name}:Port"] = port.ToString(CultureInfo.InvariantCulture),
		[$"Connections:{name}:Auth:UserName"] = userName,
		[$"Connections:{name}:Auth:Password"] = password,
	};

	public static ServiceCollection Services(
		Dictionary<string, string?> settings,
		Action<MailKitMailboxOptions>? options = null,
		bool plain = true,
		ILoggerFactory? log = null,
		string? serviceKey = null)
	{
		ServiceCollection services = new();
		_ = services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddWorkflowWorker(builder => builder.AddMailKitMailboxSteps(serviceKey));
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(serviceKey ?? Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (plain)
		{
			UsePlainText(services);
		}

		return services;
	}

	public static void UsePlainText(IServiceCollection services) => services.Replace(ServiceDescriptor.Singleton(static provider => new ImapConnector(
		provider.GetRequiredService<IConnectionSecrets>(), provider.GetRequiredService<IConnectionAccessTokenProvider>())
	{
		Connect = static (client, host, port, _, cancellationToken) => client.ConnectAsync(host, port, SecureSocketOptions.None, cancellationToken),
	}));

	public static IMailboxSteps Steps(this IServiceProvider provider) => provider.GetRequiredService<IMailboxSteps>();
}
