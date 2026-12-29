// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Ftp.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Builds the Ftp steps over connections of the configuration, as a host does, and a stand-in for the server.</summary>
internal static class FtpStepsHost
{
	public const string NAME = "partner";

	public const string PASSWORD = "zq9 ftp secret";

	/// <summary>Gets the settings of a connection, with <paramref name="changes"/> applied; a <see langword="null"/> value removes a setting.</summary>
	public static Dictionary<string, string?> Connection(params (string Key, string? Value)[] changes)
	{
		Dictionary<string, string?> settings = new()
		{
			[$"Connections:{NAME}:Type"] = "ftp",
			[$"Connections:{NAME}:Host"] = "ftp.example.test",
			[$"Connections:{NAME}:Auth:UserName"] = "alice",
			[$"Connections:{NAME}:Auth:Password"] = PASSWORD,
		};

		foreach ((string key, string? value) in changes)
		{
			if (value is null)
			{
				_ = settings.Remove($"Connections:{NAME}:{key}");
			}
			else
			{
				settings[$"Connections:{NAME}:{key}"] = value;
			}
		}

		return settings;
	}

	/// <summary>Builds the steps; with no <paramref name="server"/> they connect with FluentFTP, as in a host.</summary>
	public static ServiceProvider Services(
		FakeFtpConnection? server,
		Action<FtpStepOptions>? options = null,
		Dictionary<string, string?>? settings = null,
		ILoggerFactory? log = null,
		FtpSessionRules? rules = null,
		Action<IServiceCollection>? replace = null)
	{
		Dictionary<string, string?> configuration = settings ?? Connection();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());
		_ = services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());
		_ = services.AddWorkflowWorker(static builder => builder.AddFtpSteps());
		if (log is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(log)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		if (options is not null)
		{
			_ = services.Configure(Microsoft.Extensions.Options.Options.DefaultName, options);
		}

		if (rules is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new FtpConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = (session, cancellationToken) => FluentFtpConnection.OpenAsync(session, rules, cancellationToken),
			}));
		}

		if (server is not null)
		{
			_ = services.Replace(ServiceDescriptor.Singleton(provider => new FtpConnector(provider.GetRequiredService<IConnectionSecrets>())
			{
				Connect = server.ConnectAsync,
			}));
		}

		replace?.Invoke(services);
		return services.BuildServiceProvider();
	}

	public static IFtpSteps Steps(this IServiceProvider provider) => provider.GetRequiredService<IFtpSteps>();
}
