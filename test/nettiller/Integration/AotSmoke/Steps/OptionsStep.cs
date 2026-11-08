// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The options: values from an in-memory configuration reach the options classes through the source-generated binder (a time span, a number, a flag, a list, a dictionary, an
/// enumeration), the validators accept them, and invalid values are refused with messages that name the option and never carry its value.
/// </summary>
internal static class OptionsStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("options");
		ServiceProvider provider = host.Provider;

		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions lab = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(SmokeHost.LAB_KEY);
		SmokeOutput.Fact("default user", options.Username ?? "(none)");
		SmokeOutput.Fact("default connection timeout", options.ConnectionTimeout.ToString("c", CultureInfo.InvariantCulture));
		SmokeOutput.Fact("default read timeout", options.ReadTimeout.ToString("c", CultureInfo.InvariantCulture));
		SmokeOutput.Fact("default extra secret patterns", SmokeOutput.Number(options.SecretLinePatterns.Count));
		SmokeOutput.Fact("default pool", SmokeOutput.YesNo(options.SessionPoolEnabled));
		SmokeOutput.Fact("lab pool", SmokeOutput.YesNo(lab.SessionPoolEnabled));
		SmokeOutput.Fact("lab pool size", SmokeOutput.Number(lab.SessionPoolMaxIdleSessions));
		ConnectRetryOptions labRetry = provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>().Get(SmokeHost.LAB_KEY);
		SmokeOutput.Fact("lab connect attempts", SmokeOutput.Number(labRetry.MaxAttempts));
		SmokeOutput.Fact("lab retry delay", labRetry.InitialDelay.ToString("c", CultureInfo.InvariantCulture));
		SmokeOutput.Check("the lab domain has no user name of its own in the options", lab.Username is null);

		TelnetOptions telnet = provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue;
		SmokeOutput.Fact("telnet allowed", SmokeOutput.YesNo(telnet.Allow));

		SshOptions ssh = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(SmokeHost.SSH_KEY);
		SmokeOutput.Fact("ssh host key mode", ssh.HostKeyVerification.ToString());
		SmokeOutput.Fact("ssh keep-alive", ssh.KeepAliveInterval.ToString("c", CultureInfo.InvariantCulture));
		SmokeOutput.Fact("ssh channels", SmokeOutput.Number(ssh.MaxConcurrentChannels));
		SmokeOutput.Fact("ssh keyboard-interactive", SmokeOutput.YesNo(ssh.AllowKeyboardInteractive));

		provider.GetRequiredService<IStartupValidator>().Validate();
		SmokeOutput.Check("the options of both domains pass the validation at start", true);

		ReportRefusal("nettiller options", NetTillerRefusal());
		ReportRefusal("resilience options", ResilienceRefusal());
		ReportRefusal("ssh options", SshRefusal());
		return Task.CompletedTask;
	}

	private static void ReportRefusal(string what, string[] failures)
	{
		SmokeOutput.Fact(what + " refused", SmokeOutput.Number(failures.Length));
		foreach (string failure in failures)
		{
			SmokeOutput.Line("  " + failure);
		}

		SmokeOutput.Check(what + " are refused when invalid", failures.Length > 0);
	}

	private static string[] NetTillerRefusal()
	{
		Dictionary<string, string?> invalid = new(StringComparer.Ordinal)
		{
			["NetTiller:SessionPoolIdleTimeout"] = "00:00:00",
			["NetTiller:SessionLogDirectory"] = "relative/directory",
		};

		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(invalid).Build());
		_ = services.AddNetTiller("NetTiller");
		using ServiceProvider provider = services.BuildServiceProvider();

		try
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			return [];
		}
		catch (OptionsValidationException ex)
		{
			return [.. ex.Failures.Order(StringComparer.Ordinal)];
		}
	}

	private static string[] ResilienceRefusal()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers()).UseConnectRetryPolicy(static options => options.MaxAttempts = 99, validateOptionsOnStart: true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// The options are refused by the validation at start, which the verb asks for, and not only when the policy is first used.
		try
		{
			provider.GetRequiredService<IStartupValidator>().Validate();
			return [];
		}
		catch (OptionsValidationException ex)
		{
			return [.. ex.Failures.Order(StringComparer.Ordinal)];
		}
	}

	private static string[] SshRefusal()
	{
		Dictionary<string, string?> invalid = new(StringComparer.Ordinal)
		{
			["Ssh:MaxConcurrentChannels"] = "0",
			["Ssh:KeepAliveInterval"] = "-00:00:05",
		};

		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(invalid).Build());
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers()).UseSshProtocol("Ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		try
		{
			_ = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue;
			return [];
		}
		catch (OptionsValidationException ex)
		{
			return [.. ex.Failures.Order(StringComparer.Ordinal)];
		}
	}
}
